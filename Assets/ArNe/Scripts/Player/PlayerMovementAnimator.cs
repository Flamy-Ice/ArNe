using UnityEngine;

namespace ArNe.Player
{
    [DisallowMultipleComponent, RequireComponent(typeof(PlayerMotor))]
    [AddComponentMenu("ArNe/Player/Movement Animator")]
    public sealed class PlayerMovementAnimator : MonoBehaviour
    {
        private enum MotionState
        {
            Idle = 0, Walk = 1, Sprint = 2, CrouchIdle = 3, CrouchMove = 4,
            Rise = 5, Fall = 6, Dash = 7, Slide = 8, Mantle = 9,
            WallSlide = 10, LadderIdle = 11, LadderUp = 12, LadderDown = 13,
            FastFall = 14, Vault = 15
        }

        [SerializeField] private Animator _animator;

        private static readonly int StateId = Animator.StringToHash("MotionState");
        private static readonly int JumpKindId = Animator.StringToHash("JumpKind");
        private static readonly int SpeedId = Animator.StringToHash("Speed");
        private static readonly int VelocityXId = Animator.StringToHash("VelocityX");
        private static readonly int VelocityYId = Animator.StringToHash("VelocityY");
        private static readonly int FacingId = Animator.StringToHash("Facing");
        private static readonly int LandId = Animator.StringToHash("Land");

        private PlayerMotor _motor;
        private Animator _boundAnimator;
        private RuntimeAnimatorController _boundController;
        private bool _canDrive;
        private bool _hasJumpKind;
        private bool _hasSpeed;
        private bool _hasVelocityX;
        private bool _hasVelocityY;
        private bool _hasFacing;
        private bool _hasLand;
        private bool _hasSample;
        private bool _wasGrounded;
        private MotionState _previousState;

        private void Awake() => _motor = GetComponent<PlayerMotor>();

        private void OnEnable() => _motor.Warped += OnWarp;

        private void OnDisable()
        {
            _motor.Warped -= OnWarp;
            ResetSample();
        }

        private void Update()
        {
            var controller = _animator != null ? _animator.runtimeAnimatorController : null;
            if (_boundAnimator != _animator || _boundController != controller)
                Bind(controller);

            if (!_canDrive || _animator == null || !_animator.isActiveAndEnabled || !_motor.isActiveAndEnabled)
                return;

            var velocity = _motor.Velocity;
            var speed = Mathf.Abs(velocity.x);
            var state = SelectState(speed, velocity.y);
            _animator.SetInteger(StateId, (int)state);
            if (_hasJumpKind)
                _animator.SetInteger(JumpKindId, (int)_motor.ActiveJump);
            if (_hasSpeed)
                _animator.SetFloat(SpeedId, speed);
            if (_hasVelocityX)
                _animator.SetFloat(VelocityXId, velocity.x);
            if (_hasVelocityY)
                _animator.SetFloat(VelocityYId, velocity.y);
            if (_hasFacing)
                _animator.SetFloat(FacingId, _motor.Facing);

            if (_hasLand && _hasSample && !_wasGrounded && _motor.IsGrounded && IsAirState(_previousState))
                _animator.SetTrigger(LandId);
            _wasGrounded = _motor.IsGrounded;
            _previousState = state;
            _hasSample = true;
        }

        private void Bind(RuntimeAnimatorController controller)
        {
            ResetSample();
            _boundAnimator = _animator;
            _boundController = controller;
            _hasLand = false;
            _canDrive = false;
            if (_animator == null || controller == null)
                return;

            if (_animator.transform == transform || !_animator.transform.IsChildOf(transform))
            {
                Debug.LogError("Movement animation requires an Animator on a child of the player.", this);
                return;
            }

            _animator.applyRootMotion = false;
            var parameters = _animator.parameters;
            _canDrive = HasParameter(parameters, StateId, AnimatorControllerParameterType.Int);
            if (!_canDrive)
            {
                Debug.LogWarning("Movement animation requires an integer MotionState parameter.", this);
                return;
            }

            _hasJumpKind = HasParameter(parameters, JumpKindId, AnimatorControllerParameterType.Int);
            _hasSpeed = HasParameter(parameters, SpeedId, AnimatorControllerParameterType.Float);
            _hasVelocityX = HasParameter(parameters, VelocityXId, AnimatorControllerParameterType.Float);
            _hasVelocityY = HasParameter(parameters, VelocityYId, AnimatorControllerParameterType.Float);
            _hasFacing = HasParameter(parameters, FacingId, AnimatorControllerParameterType.Float);
            _hasLand = HasParameter(parameters, LandId, AnimatorControllerParameterType.Trigger);
        }

        private MotionState SelectState(float speed, float verticalSpeed)
        {
            const float idleSpeed = 0.1f;
            if (_motor.IsClimbingLadder)
            {
                if (Mathf.Abs(verticalSpeed) <= idleSpeed)
                    return MotionState.LadderIdle;
                return verticalSpeed > 0f ? MotionState.LadderUp : MotionState.LadderDown;
            }

            if (_motor.IsDashing)
                return MotionState.Dash;
            if (_motor.IsTraversingLedge)
                return _motor.IsVaulting ? MotionState.Vault : MotionState.Mantle;
            if (_motor.IsSliding)
                return MotionState.Slide;
            if (_motor.IsWallSliding)
                return MotionState.WallSlide;
            if (_motor.IsFastFalling)
                return MotionState.FastFall;
            if (!_motor.IsGrounded)
                return verticalSpeed > idleSpeed ? MotionState.Rise : MotionState.Fall;
            if (_motor.IsCrouched)
                return speed > idleSpeed ? MotionState.CrouchMove : MotionState.CrouchIdle;
            if (speed <= idleSpeed)
                return MotionState.Idle;
            return _motor.IsSprinting ? MotionState.Sprint : MotionState.Walk;
        }

        private static bool HasParameter(AnimatorControllerParameter[] parameters, int id, AnimatorControllerParameterType type)
        {
            foreach (var parameter in parameters)
                if (parameter.nameHash == id && parameter.type == type)
                    return true;

            return false;
        }

        private static bool IsAirState(MotionState state) =>
            state is MotionState.Rise or MotionState.Fall or MotionState.FastFall or MotionState.WallSlide or MotionState.Dash;

        private void OnWarp(Vector3 _) => ResetSample();

        private void ResetSample()
        {
            _hasSample = false;
            if (_hasLand && _boundAnimator != null && _boundAnimator.runtimeAnimatorController == _boundController)
                _boundAnimator.ResetTrigger(LandId);
        }
    }
}
