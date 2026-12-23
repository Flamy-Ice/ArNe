using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ArNe.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider), typeof(PlayerInputAdapter))]
    [AddComponentMenu("ArNe/Player/Player Motor")]
    public sealed partial class PlayerMotor : MonoBehaviour
    {
        public enum JumpKind { None = 0, Ground = 1, Crouch = 2, Slide = 3, Wall = 4, Ladder = 5 }

        [SerializeField] private PlayerMovementTuning _tuning;
        [SerializeField] private LayerMask _worldLayers;

        private Rigidbody _body;
        private CapsuleCollider _capsule;
        private PlayerInputAdapter _input;
        private PlanarCapsuleQueries _queries;
        private MovementAbilities _abilities;
        private float _standingHeight;
        private float _crouchHeight;
        private float _collisionSkin;
        private float _gravity;
        private float _jumpSpeed;
        private float _downhillSlideNormalX;
        private float _move;
        private bool _sprintHeld;
        private bool _crouchHeld;
        private bool _jumpHeld;
        private bool _dashPressed;
        private bool _jumpRising;
        private bool _jumpCut;
        private bool _airDashUsed;
        private bool _mustLeaveGround;
        private bool _restoreInterpolation;
        private bool _reportedPenetration;
        private int _inputRevision;
        private float _dashRemaining;
        private float _cooldown;
        private float _dashExitY;
        private float _dashSpeed;
        private Vector2 _requestedDashDirection;
        private Vector2 _dashDirection;
        private MovementAbilities _activeDashAbility;
        private double _jumpPressedAt = double.NegativeInfinity;
        private bool _queuedJumpReleased;
        private bool _activeJumpReleased;
        private double _lastGroundedAt = double.NegativeInfinity;
        private Vector2 _groundNormal = Vector2.up;
        private Vector2 _velocity;

        public Vector2 Velocity => _velocity;
        public JumpKind ActiveJump { get; private set; }
        public bool IsGrounded { get; private set; }
        public bool IsCrouched { get; private set; }
        public bool IsSprinting { get; private set; }
        public bool IsDashing => _dashRemaining > 0f;
        public bool CanDash => (Has(MovementAbilities.Dash) || Has(MovementAbilities.UpwardDash)) && !IsCrouched && !IsDashing && !IsTraversingLedge && !IsClimbingLadder
            && _cooldown <= 0f && (Resonance == ResonanceMode.Frustration ? BlinkCharges > 0 : IsGrounded || !_airDashUsed);
        public float Facing { get; private set; } = 1f;
        public float CapsuleHeight => _capsule.height;
        public event Action<Vector3> Warped;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _capsule = GetComponent<CapsuleCollider>();
            _input = GetComponent<PlayerInputAdapter>();
            if (_tuning == null || _worldLayers.value == 0 || (_worldLayers.value & (1 << gameObject.layer)) != 0
                || _capsule.direction != 1 || _capsule.isTrigger || Quaternion.Angle(transform.rotation, Quaternion.identity) > 0.01f
                || (transform.lossyScale - Vector3.one).sqrMagnitude > 0.0001f)
            {
                Debug.LogError("PlayerMotor requires tuning, a world-only mask and an upright non-trigger capsule at unit scale.", this);
                enabled = false;
                return;
            }

            _body.isKinematic = true;
            _body.useGravity = false;
            _body.interpolation = RigidbodyInterpolation.Interpolate;
            _body.constraints = RigidbodyConstraints.FreezePositionZ | RigidbodyConstraints.FreezeRotation;
            _standingHeight = _capsule.height;
            _crouchHeight = Mathf.Clamp(_tuning.CrouchHeight, _capsule.radius * 2f, _standingHeight);
            SetCapsuleHeight(_standingHeight);
            _collisionSkin = Mathf.Clamp(_tuning.Skin, 0.001f, _capsule.radius * 0.2f);
            _actorMask = LayerMask.GetMask("Actor") & _worldLayers.value;
            _queries = new PlanarCapsuleQueries(gameObject.scene.GetPhysicsScene(), _capsule, _worldLayers, _actorMask,
                _collisionSkin, _tuning.MaximumSlope);
            _reactToAngerDash = TryReactToAngerDash;
            _gravity = 2f * _tuning.JumpHeight / (_tuning.RiseTime * _tuning.RiseTime);
            _jumpSpeed = _gravity * _tuning.RiseTime;
            _downhillSlideNormalX = Mathf.Sin(_tuning.DownhillSlideMinimumAngle * Mathf.Deg2Rad);
            var slideSpeedRange = Mathf.Max(0.1f, _tuning.SlideMinimumEntrySpeed - _tuning.CrouchSpeed);
            _slideCoastBrake = Mathf.Min(_tuning.SlideBrake, slideSpeedRange / _tuning.SlideDuration);
            _inputRevision = _input.Revision;
        }

        private void OnDisable()
        {
            RestoreInterpolation();
            if (_input != null)
                _input.ClearCommands();
            ClearMotion();
        }

        internal void SetAbility(MovementAbilities ability, bool enabled)
        {
            if (enabled)
            {
                _abilities |= ability;
                return;
            }

            _abilities &= ~ability;
            switch (ability)
            {
                case MovementAbilities.Sprint:
                    _sprintHeld = false;
                    _slideComboConsumed = false;
                    _input?.Discard(PlayerInputAdapter.Intent.Sprint);
                    break;
                case MovementAbilities.Jump:
                    if (!Has(MovementAbilities.Wall) && !Has(MovementAbilities.Ladder))
                    {
                        _jumpPressedAt = double.NegativeInfinity;
                        _jumpHeld = false;
                        _input?.Discard(PlayerInputAdapter.Intent.Jump);
                    }
                    break;
                case MovementAbilities.Dash:
                case MovementAbilities.UpwardDash:
                    if (IsDashing && _activeDashAbility == ability)
                        EndDash(true);
                    if (!Has(MovementAbilities.Dash) && !Has(MovementAbilities.UpwardDash))
                    {
                        _dashPressed = false;
                        _input?.Discard(PlayerInputAdapter.Intent.Dash);
                    }
                    break;
                case MovementAbilities.Crouch:
                    if (!Has(MovementAbilities.Slide) && !Has(MovementAbilities.FastFall))
                    {
                        _crouchHeld = false;
                        _input?.Discard(PlayerInputAdapter.Intent.Crouch);
                    }
                    break;
                case MovementAbilities.Slide:
                    _isSliding = false;
                    _slidePressedAt = double.NegativeInfinity;
                    _slideComboConsumed = false;
                    break;
                case MovementAbilities.Ledges:
                    _traversal = TraversalStage.None;
                    break;
                case MovementAbilities.Wall:
                    _wallSide = 0f;
                    _wallKickRemaining = 0f;
                    IsWallSliding = false;
                    break;
                case MovementAbilities.FastFall:
                    IsFastFalling = false;
                    break;
                case MovementAbilities.Ladder:
                    ClearLadder();
                    _input?.Discard(PlayerInputAdapter.Intent.Climb);
                    break;
            }
        }

        // Call from the physics step. The destination must fit the standing capsule.
        public bool TryTeleport(Vector3 feetPosition)
        {
            feetPosition.z = 0f;
            if (!isActiveAndEnabled || _queries == null)
                return false;
            if (!_queries.Fits(feetPosition, _standingHeight, 0f))
                return false;

            var displacement = feetPosition - transform.position;
            _input.ClearCommands();
            ClearMotion();
            Facing = 1f;
            IsCrouched = false;
            SetCapsuleHeight(_standingHeight);
            _body.interpolation = RigidbodyInterpolation.None;
            _body.position = feetPosition;
            _restoreInterpolation = true;
            Warped?.Invoke(displacement);
            return true;
        }

        private void FixedUpdate()
        {
            RestoreInterpolation();
            var dt = Time.fixedDeltaTime;
            var now = Time.fixedTimeAsDouble;
            var move = ReadInput();
            if (Mathf.Abs(move) > 0.001f && !IsDashing && !IsSliding && !IsTraversingLedge)
                Facing = Mathf.Sign(move);
            _cooldown = Mathf.Max(0f, _cooldown - dt);
            if (Resonance == ResonanceMode.Frustration && now <= _queuedBlinkUntil)
                _dashPressed = true;
            // Airborne dash momentum should blend back to running before ordinary air control takes over.
            if (IsGrounded || Mathf.Abs(_velocity.x) <= _tuning.SprintSpeed)
                _dashRecoveryRemaining = Mathf.Max(0f, _dashRecoveryRemaining - dt);
            _wallKickRemaining = Mathf.Max(0f, _wallKickRemaining - dt);
            IsFastFalling = false;

            var position = _body.position;
            position.z = 0f;
            UpdateActorPassage(position);
            CarryFromPlatform(ref position);
            if (!_queries.TryRecover(ref position, IsClimbingLadder ? _ladder.ThroughPlatform : null))
            {
                if (!_reportedPenetration)
                {
                    Debug.LogWarning("PlayerMotor could not resolve the capsule overlap on the XY plane.", this);
                    _reportedPenetration = true;
                }
                _velocity = Vector2.zero;
                IsGrounded = false;
                return;
            }
            _reportedPenetration = false;

            RefreshGround(ref position, now, move);
            TryStartSlide(move, now);
            if (TryClimb(ref position, move, now, dt))
            {
                _dashPressed = false;
                _slidePressedAt = double.NegativeInfinity;
                RefreshGround(ref position, now, move);
                _body.MovePosition(position);
                return;
            }
            UpdateStance(position);
            if (StepCeiling(ref position, move, now, dt))
            {
                _body.MovePosition(position);
                return;
            }
            TryStartDash(position, now);
            _dashPressed = false;
            IsSprinting = !IsDashing && !IsCrouched && !IsTraversingLedge && _sprintHeld
                && !IsSlideComboHeld && Has(MovementAbilities.Sprint) && Mathf.Abs(move) > 0.001f;
            var landingSpeed = IsGrounded ? 0f : Mathf.Max(0f, -_velocity.y);
            if (IsDashing && Resonance == ResonanceMode.Frustration)
                StepBlink(ref position, now);
            else if (IsDashing)
                StepDash(ref position, dt);
            else if (IsTraversingLedge)
                StepTraversal(ref position, dt);
            else
                StepLocomotion(ref position, move, now, dt);

            RefreshGround(ref position, now, move, landingSpeed);
            _body.MovePosition(position);
        }

        private float ReadInput()
        {
            if (_inputRevision != _input.Revision)
            {
                ClearIntent();
                _inputRevision = _input.Revision;
            }

            var briefMove = 0f;
            while (_input.TryRead(out var command))
            {
                var pressed = command.Value > 0f;
                switch (command.Action)
                {
                    case PlayerInputAdapter.Intent.Move:
                        _move = Mathf.Clamp(command.Value, -1f, 1f);
                        if (_move != 0f)
                            briefMove = _move;
                        break;
                    case PlayerInputAdapter.Intent.Sprint:
                        if (!_sprintHeld && pressed && !IsSliding)
                            _slideComboConsumed = false;
                        _sprintHeld = pressed && Has(MovementAbilities.Sprint);
                        break;
                    case PlayerInputAdapter.Intent.Jump:
                        var held = pressed && (Has(MovementAbilities.Jump) || Has(MovementAbilities.Wall) || Has(MovementAbilities.Ladder));
                        if (held == _jumpHeld)
                            break;
                        _jumpHeld = held;
                        if (held)
                        {
                            _jumpPressedAt = command.Time;
                            _queuedJumpReleased = false;
                            _dashBufferedJump = IsDashing && _dashRemaining <= _tuning.JumpBuffer;
                        }
                        else
                        {
                            _queuedJumpReleased = true;
                            _activeJumpReleased = true;
                        }
                        break;
                    case PlayerInputAdapter.Intent.Climb:
                        _climb = Has(MovementAbilities.Ladder) ? Mathf.Clamp(command.Value, -1f, 1f) : 0f;
                        if (Mathf.Abs(_climb) < ClimbThreshold || Mathf.Sign(_climb) != _blockedClimbSign)
                            _blockedClimbSign = 0f;
                        break;
                    case PlayerInputAdapter.Intent.Dash:
                        if (!_dashPressed && pressed && (Has(MovementAbilities.Dash) || Has(MovementAbilities.UpwardDash)))
                        {
                            _dashPressed = true;
                            _requestedDashDirection = command.Direction != Vector2.zero
                                ? command.Direction
                                : new Vector2(_move == 0f ? Facing : Mathf.Sign(_move), 0f);
                            if (Resonance == ResonanceMode.Frustration && _cooldown > 0f
                                && _cooldown <= BlinkRepeatSeconds && BlinkCharges > 0)
                                _queuedBlinkUntil = command.Time + BlinkRepeatSeconds;
                        }
                        break;
                    case PlayerInputAdapter.Intent.Crouch:
                        if (pressed && !_crouchHeld && !IsGrounded && !double.IsPositiveInfinity(_angerDropReadyAt))
                            _angerDropRequested = true;
                        _crouchHeld = pressed;
                        if (pressed)
                        {
                            if (IsSliding)
                                _slideComboConsumed = true;
                            else if (Has(MovementAbilities.Slide))
                                _slidePressedAt = command.Time;
                        }
                        else
                        {
                            _slideComboConsumed = false;
                            _ignoreCrouchUntilReleased = false;
                        }
                        break;
                }
            }
            return _move != 0f ? _move : briefMove;
        }

        private void RefreshGround(ref Vector3 position, double now, float move, float landingSpeed = 0f)
        {
            if (IsClimbingLadder)
            {
                IsGrounded = false;
                _groundCollider = null;
                return;
            }
            // A newly launched jump leaves the snap range before ground detection resumes.
            if (_mustLeaveGround && _velocity.y > 0f)
            {
                IsGrounded = false;
                _groundCollider = null;
                return;
            }
            _mustLeaveGround = false;
            if (_velocity.y > 0f || IsTraversingLedge
                || !_queries.TryGround(position, _tuning.GroundSnap, out var adjustment, out _groundNormal, out _groundCollider))
            {
                IsGrounded = false;
                _groundCollider = null;
                return;
            }

            var landed = !IsGrounded;
            IsGrounded = true;
            ActiveJump = JumpKind.None;
            position.y -= adjustment;
            landingSpeed = Mathf.Max(landingSpeed, -_velocity.y);
            if (IsDashing && _dashDirection.y < 0f)
                EndDash(true);
            _velocity.y = 0f;
            RecordPlatformVelocity();
            _lastGroundedAt = _queries.IsActor(_groundCollider) ? double.NegativeInfinity : now;
            _airDashUsed = false;
            _jumpRising = false;
            _airCarry = 0f;
            _wallSide = 0f;
            IsWallSliding = false;
            if (IsSliding && IsUphill(Mathf.Sign(_velocity.x)))
                _isSliding = false;
            if (landed)
            {
                if (_angerDropping)
                {
                    _angerDropCooldownUntil = now + AngerDropRecoverySeconds;
                    LastAngerLandingAt = now;
                    LastAngerLandingPosition = position;
                }
                TryStartSlide(move, now, landingSpeed);
            }
            ClearResonanceJump();
        }

        private void UpdateStance(Vector3 position)
        {
            if (IsSliding)
                return;
            var crouch = _crouchHeld && !_ignoreCrouchUntilReleased && !IsSlideComboHeld && Has(MovementAbilities.Crouch);
            if (crouch && IsGrounded && !IsDashing && !IsTraversingLedge)
            {
                if (!IsCrouched)
                {
                    IsCrouched = true;
                    SetCapsuleHeight(_crouchHeight);
                }
            }
            else if (IsCrouched && !crouch && _queries.CanStand(position, _standingHeight))
            {
                IsCrouched = false;
                SetCapsuleHeight(_standingHeight);
            }
        }

        private void TryStartDash(Vector3 position, double now)
        {
            if (!_dashPressed || !CanDash)
                return;

            var directional = Has(MovementAbilities.Dash);
            var aim = _requestedDashDirection;
            if (!directional && aim.y <= 0f)
                return;

            if (IsGrounded && aim.y < 0f)
            {
                if (Mathf.Abs(aim.x) < 0.001f)
                    return;
                aim = new Vector2(Mathf.Sign(aim.x), 0f);
            }

            _activeDashAbility = directional ? MovementAbilities.Dash : MovementAbilities.UpwardDash;
            _dashDirection = directional ? aim.normalized : Vector2.up;
            if (Mathf.Abs(_dashDirection.x) > 0.001f)
                Facing = Mathf.Sign(_dashDirection.x);
            _dashSpeed = Has(MovementAbilities.UpwardDash)
                ? Mathf.Lerp(_tuning.DashSpeed, _tuning.UpwardDashSpeed, Mathf.Max(0f, _dashDirection.y))
                : _tuning.DashSpeed;
            _dashRemaining = _tuning.DashDuration;
            if (Resonance == ResonanceMode.Sadness)
                _dashProtectionUntil = now + (double)_dashRemaining + SadnessDashGraceSeconds;
            if (Resonance != ResonanceMode.Neutral)
            {
                LastResonantDashAt = now;
                LastDashOrigin = position;
                LastDashEnd = position;
                if (Resonance is ResonanceMode.Inspiration or ResonanceMode.Frustration)
                {
                    _passingActors = true;
                    _queries.IgnoredLayers = _actorMask;
                }
                if (Resonance != ResonanceMode.Anger || IsGrounded || _angerDropping)
                    ClearResonanceJump();
            }
            ActiveJump = JumpKind.None;
            _airCarry = 0f;
            IsWallSliding = false;
            _dashExitY = _velocity.y;
            var upward = _dashDirection.y > 0f;
            _airDashUsed |= !IsGrounded || upward;
            if (upward)
            {
                IsGrounded = false;
                _groundCollider = null;
                _lastGroundedAt = double.NegativeInfinity;
            }
            _velocity = _dashDirection * _dashSpeed;
        }

        private void StepDash(ref Vector3 position, float dt)
        {
            var duration = Mathf.Min(dt, _dashRemaining);
            _velocity = _dashDirection * _dashSpeed;
            var motion = _velocity * duration;
            if (IsGrounded && _dashDirection.y == 0f)
                motion.y = -motion.x * _groundNormal.x / _groundNormal.y;
            if (Resonance == ResonanceMode.Inspiration)
                _dashProtectionUntil = Time.fixedTimeAsDouble + dt * 0.5d;
            _queries.Move(ref position, motion, ref _velocity, true, out var blocked, dashStopsOnGround: _dashDirection.y < 0f,
                reactToDash: Resonance == ResonanceMode.Anger ? _reactToAngerDash : null);
            LastDashEnd = position;
            _dashRemaining -= duration;
            if (blocked || _dashRemaining <= 0.00001f)
                EndDash(blocked);
        }

        private void EndDash(bool blocked)
        {
            _dashRemaining = 0f;
            var exitSpeed = _dashDirection.y * _dashSpeed * 0.22f;
            if (_dashDirection.y == 0f)
                _velocity.y = _dashExitY;
            else if (blocked || _dashDirection.y > 0f)
                _velocity.y = blocked ? 0f : exitSpeed;
            else
                _velocity.y = Mathf.Min(exitSpeed, _dashExitY);
            _cooldown = Resonance switch
            {
                ResonanceMode.Inspiration => 0.44f,
                ResonanceMode.Anger => 0.58f,
                ResonanceMode.Sadness => 0.65f,
                _ => _tuning.DashCooldown
            };
            _dashRecoveryRemaining = blocked ? 0f : _tuning.DashRecoveryTime;
        }

        private void StepLocomotion(ref Vector3 position, float input, double now, float dt)
        {
            UpdateWallContact(position, input, now);
            var jumped = !_angerDropping && TryJump(position, now);
            if (!jumped && !_angerDropping && !(_angerDropRequested && now >= _angerDropReadyAt)
                && TryStartTraversal(position, input))
            {
                StepTraversal(ref position, dt);
                return;
            }
            if (IsSliding && IsGrounded)
            {
                StepSlide(ref position, input, dt);
                return;
            }
            if (IsSliding)
            {
                _isSliding = false;
                _slideComboConsumed = false;
            }
            var speed = IsCrouched ? _tuning.CrouchSpeed
                : IsSprinting ? _tuning.SprintSpeed
                : Has(MovementAbilities.Walk) ? _tuning.WalkSpeed : 0f;
            if (_airCarry * input < 0f)
                _airCarry = 0f;
            var target = speed * input + _airCarry;
            var hasSteering = Mathf.Abs(input) >= 0.001f;
            var airDashCoast = !IsGrounded && !hasSteering && _dashRecoveryRemaining > 0f;
            if (airDashCoast)
                target = Mathf.Sign(_velocity.x) * Mathf.Min(Mathf.Abs(_velocity.x), _tuning.WalkSpeed);

            var rate = target * _velocity.x < 0f ? _tuning.Reversal
                : Mathf.Abs(target) < Mathf.Abs(_velocity.x) ? _tuning.Braking : _tuning.Acceleration;
            var coasting = target * _velocity.x > 0f && Mathf.Abs(target) < Mathf.Abs(_velocity.x);
            if (!IsGrounded && coasting)
                rate = _tuning.CarryDecay;
            if (_dashRecoveryRemaining > 0f)
            {
                if (IsGrounded && !hasSteering)
                    rate = Mathf.Min(_tuning.DashReleaseBrake, _tuning.Braking);
                else if (coasting)
                    rate = _tuning.DashCoastBrake;
            }
            var control = IsGrounded ? 1f : _tuning.AirControl;
            if (!IsGrounded && _velocity.y < -0.5f && _tuning.LandingAssistDistance > 0f
                && _queries.HasLanding(position, _tuning.LandingAssistDistance))
            {
                control *= _tuning.LandingControlMultiplier;
            }
            if (_wallKickRemaining <= 0f && (IsGrounded || hasSteering || airDashCoast) && (!jumped || !coasting))
                _velocity.x = Mathf.MoveTowards(_velocity.x, target, rate * control * dt);
            _airCarry = Mathf.MoveTowards(_airCarry, 0f, _tuning.CarryDecay * dt);

            var motion = new Vector2(_velocity.x * dt, 0f);
            if (IsGrounded)
            {
                motion.y = -motion.x * _groundNormal.x / _groundNormal.y;
            }
            else
            {
                ApplyGravity(dt);
                motion.y = _velocity.y * dt;
            }
            var cornerCorrection = _jumpRising && Has(MovementAbilities.Ledges) ? _cornerRemaining : 0f;
            var wasRising = _velocity.y > 0f;
            var correctionSpent = _queries.Move(ref position, motion, ref _velocity, false, out _, cornerCorrection);
            _cornerRemaining = Mathf.Max(0f, _cornerRemaining - correctionSpent);
            if (wasRising && _velocity.y <= 0f)
            {
                if (Resonance == ResonanceMode.Sadness && _queries.HasCeiling(position))
                {
                    IsCeilingAttached = true;
                    IsSprinting = false;
                    _velocity = Vector2.zero;
                }
                _jumpRising = false;
                _cornerRemaining = 0f;
            }
        }

        private bool TryJump(Vector3 position, double now)
        {
            var groundJump = Has(MovementAbilities.Jump) && now - _lastGroundedAt <= _tuning.CoyoteTime;
            var wallJump = !groundJump && !IsGrounded && Has(MovementAbilities.Wall) && _wallSide != 0f
                && now - _wallContactAt <= 0.075f && _wallKickRemaining <= 0f;
            if (!HasQueuedJump(now))
                return false;
            if (!groundJump && !wallJump)
                return false;
            var fromSlide = IsSliding;
            var fromCrouch = IsCrouched;
            if (fromCrouch)
            {
                if (!_queries.CanStand(position, _standingHeight))
                    return false;
                _isSliding = false;
                _ignoreCrouchUntilReleased = _crouchHeld && !fromSlide;
                if (fromSlide)
                    _slideComboConsumed = false;
                IsCrouched = false;
                SetCapsuleHeight(_standingHeight);
            }

            if (wallJump)
            {
                LaunchWallJump();
                if (Resonance == ResonanceMode.Frustration)
                    _velocity *= 1.18f;
            }
            else
                LaunchGroundJump(fromSlide);
            MarkJumpLaunched(wallJump ? JumpKind.Wall : fromSlide ? JumpKind.Slide : fromCrouch ? JumpKind.Crouch : JumpKind.Ground);
            if (Resonance == ResonanceMode.Inspiration && groundJump)
                _jumpBoostRemaining = JumpBoostSeconds;
            if (Resonance == ResonanceMode.Anger && !IsAngerDropRecovering)
                _angerDropReadyAt = now + AngerDropDelaySeconds;
            return true;
        }

        private void MarkJumpLaunched(JumpKind kind)
        {
            ActiveJump = kind;
            _angerDropRequested = false;
            _activeJumpReleased = _queuedJumpReleased || !_jumpHeld;
            _jumpPressedAt = double.NegativeInfinity;
            _dashBufferedJump = false;
            _lastGroundedAt = double.NegativeInfinity;
            _jumpRising = true;
            _cornerRemaining = _tuning.CornerCorrection;
            _jumpCut = false;
            _mustLeaveGround = true;
            IsGrounded = false;
            _groundCollider = null;
        }

        private void ApplyGravity(float dt)
        {
            if (_angerDropping || _angerDropRequested && Time.fixedTimeAsDouble >= _angerDropReadyAt)
            {
                if (!_angerDropping)
                    _angerDropCooldownUntil = Time.fixedTimeAsDouble + AngerDropRecoverySeconds;
                _angerDropping = true;
                _jumpRising = false;
                IsFastFalling = true;
                _velocity.y = -_tuning.FastFallMaximumSpeed;
                return;
            }
            if (_jumpRising && _activeJumpReleased && !_jumpCut)
            {
                _velocity.y = Mathf.Min(_velocity.y, _jumpSpeed * _tuning.ReleaseSpeedFraction);
                _jumpCut = true;
            }

            var gravityScale = _velocity.y > 0f ? 1f : _tuning.FallGravityMultiplier;
            if (_jumpRising && !_activeJumpReleased && Mathf.Abs(_velocity.y) < _tuning.ApexSpeedThreshold)
                gravityScale *= _tuning.ApexGravityFraction;
            if (_jumpRising && !_activeJumpReleased && _jumpBoostRemaining > 0f && _velocity.y > 0f)
            {
                gravityScale *= Mathf.Lerp(1f, JumpBoostGravity, Mathf.Min(1f, _jumpBoostRemaining / dt));
                _jumpBoostRemaining = Mathf.Max(0f, _jumpBoostRemaining - dt);
            }
            else
                _jumpBoostRemaining = 0f;
            var maximumFallSpeed = _tuning.MaximumFallSpeed;
            if (_velocity.y <= 0f)
                ApplyFallControl(ref gravityScale, ref maximumFallSpeed);
            _velocity.y = Mathf.Max(-maximumFallSpeed, _velocity.y - _gravity * gravityScale * dt);
            if (_velocity.y < -_tuning.ApexSpeedThreshold)
                _jumpRising = false;
        }

        private void SetCapsuleHeight(float height)
        {
            _capsule.height = height;
            _capsule.center = Vector3.up * (height * 0.5f);
        }

        private void RestoreInterpolation()
        {
            if (!_restoreInterpolation)
                return;
            _body.interpolation = RigidbodyInterpolation.Interpolate;
            _restoreInterpolation = false;
        }

        private bool Has(MovementAbilities ability) => (_abilities & ability) != 0;

        private void ClearIntent()
        {
            _move = 0f;
            _climb = 0f;
            _blockedClimbSign = 0f;
            _dashPressed = false;
            _queuedBlinkUntil = double.NegativeInfinity;
            _sprintHeld = false;
            _crouchHeld = false;
            _angerDropRequested = false;
            _jumpHeld = false;
            _queuedJumpReleased = true;
            _activeJumpReleased = true;
            _jumpPressedAt = double.NegativeInfinity;
            _jumpBoostRemaining = 0f;
            _slidePressedAt = double.NegativeInfinity;
            _slideComboConsumed = false;
            _requestedDashDirection = Vector2.zero;
            _dashBufferedJump = false;
            _ignoreCrouchUntilReleased = false;
        }

        private void ClearMotion()
        {
            ClearIntent();
            _velocity = Vector2.zero;
            ActiveJump = JumpKind.None;
            _lastGroundedAt = double.NegativeInfinity;
            _mustLeaveGround = false;
            _jumpRising = false;
            _jumpCut = false;
            _airDashUsed = false;
            _dashRemaining = 0f;
            _cooldown = 0f;
            _groundNormal = Vector2.up;
            IsGrounded = false;
            IsSprinting = false;
            ClearTraversal();
            ClearResonanceMotion();
        }
    }
}
