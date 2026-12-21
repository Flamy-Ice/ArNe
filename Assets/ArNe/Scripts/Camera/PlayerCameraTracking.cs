using ArNe.Player;
using Unity.Cinemachine;
using UnityEngine;

namespace ArNe.Cameras
{
    [DisallowMultipleComponent, RequireComponent(typeof(CinemachineCamera), typeof(CinemachinePositionComposer))]
    [AddComponentMenu("ArNe/Camera/Player Camera Tracking")]
    public sealed class PlayerCameraTracking : CinemachineExtension
    {
        [SerializeField] private PlayerMotor _player;
        [SerializeField, Min(0f)] private float _sprintLookAhead = 1f;
        [SerializeField, Min(0f)] private float _fallLookAhead = 0.65f;
        [SerializeField, Min(0f)] private float _fastFallLookAhead = 1.65f;

        private const float SprintLeadStartSpeed = 5f;
        private const float SprintLeadFullSpeed = 9.4f;
        private const float FallLeadStartSpeed = 9f;
        private const float FallLeadFullSpeed = 21f;
        private const float HorizontalSmoothTime = 0.19f;
        private const float FallSmoothTime = 0.13f;
        private const float FallRecoverySmoothTime = 0.20f;

        private CinemachineCamera _camera;
        private CinemachinePositionComposer _composer;
        private Rigidbody _playerBody;
        private Transform _follow;
        private Vector2 _lookAhead;
        private Vector2 _lookAheadVelocity;
        private Vector3 _warpOrigin;
        private Vector3 _warpDestination;
        private int _warpFrame;
        private bool _warpPending;

        protected override void Awake()
        {
            base.Awake();
            _camera = GetComponent<CinemachineCamera>();
            _composer = GetComponent<CinemachinePositionComposer>();
            _follow = _camera.Follow;
            if (_player == null || _follow == null || !_follow.IsChildOf(_player.transform)
                || !_player.TryGetComponent(out _playerBody))
            {
                Debug.LogError("PlayerCameraTracking requires a follow target on the tracked player's Rigidbody hierarchy.", this);
                enabled = false;
            }
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (_playerBody != null)
                _player.Warped += QueueWarp;
        }

        private void OnDisable()
        {
            if (_player != null)
                _player.Warped -= QueueWarp;
            _warpPending = false;
            ResetLookAhead();
        }

        public override void PrePipelineMutateCameraStateCallback(
            CinemachineVirtualCameraBase virtualCamera, ref CameraState state, float deltaTime)
        {
            if (!Application.isPlaying || _playerBody == null)
                return;

            if (_warpPending)
            {
                ApplyWarpWhenReady();
                return;
            }

            if (deltaTime < 0f || !_camera.PreviousStateIsValid)
            {
                ResetLookAhead();
                return;
            }

            if (deltaTime <= 0f)
                return;

            var desired = GetDesiredLookAhead();
            var verticalSmoothTime = desired.y < _lookAhead.y ? FallSmoothTime : FallRecoverySmoothTime;
            _lookAhead.x = Mathf.SmoothDamp(
                _lookAhead.x, desired.x, ref _lookAheadVelocity.x, HorizontalSmoothTime, Mathf.Infinity, deltaTime);
            _lookAhead.y = Mathf.SmoothDamp(
                _lookAhead.y, desired.y, ref _lookAheadVelocity.y, verticalSmoothTime, Mathf.Infinity, deltaTime);
        }

        protected override void PostPipelineStageCallback(
            CinemachineVirtualCameraBase virtualCamera, CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
        {
            if (stage != CinemachineCore.Stage.Body || _lookAhead == Vector2.zero)
                return;

            var lookAhead = _lookAhead;
            var composition = _composer.Composition;
            var target = _follow.position - state.GetCorrectedPosition();
            if (composition.HardLimits.Enabled && target.z > 0f)
            {
                var height = state.Lens.Orthographic
                    ? 2f * state.Lens.OrthographicSize
                    : 2f * target.z * Mathf.Tan(0.5f * state.Lens.FieldOfView * Mathf.Deg2Rad);
                var width = height * state.Lens.Aspect;
                var limits = composition.HardLimitsRect;
                lookAhead.x = ClampToScreenRoom(lookAhead.x, target.x,
                    (limits.xMin - 0.5f) * width, (limits.xMax - 0.5f) * width);
                lookAhead.y = ClampToScreenRoom(lookAhead.y, target.y,
                    (0.5f - limits.yMax) * height, (0.5f - limits.yMin) * height);
            }

            state.PositionCorrection += new Vector3(lookAhead.x, lookAhead.y, 0f);
        }

        private Vector2 GetDesiredLookAhead()
        {
            if (!_player.isActiveAndEnabled || _player.IsDashing || _player.IsClimbingLadder
                || _player.IsTraversingLedge || _player.IsWallSliding)
                return Vector2.zero;

            var velocity = _player.Velocity;
            var horizontal = _player.IsSprinting
                ? Mathf.Sign(velocity.x) * _sprintLookAhead
                    * Mathf.InverseLerp(SprintLeadStartSpeed, SprintLeadFullSpeed, Mathf.Abs(velocity.x))
                : 0f;
            var fallSpeed = -velocity.y;
            if (_player.IsGrounded || fallSpeed <= 0f)
                return new Vector2(horizontal, 0f);

            var vertical = _player.IsFastFalling
                ? Mathf.Lerp(_fallLookAhead, _fastFallLookAhead, Mathf.InverseLerp(0f, FallLeadFullSpeed, fallSpeed))
                : _fallLookAhead * Mathf.InverseLerp(FallLeadStartSpeed, FallLeadFullSpeed, fallSpeed);
            return new Vector2(horizontal, -vertical);
        }

        private void QueueWarp(Vector3 displacement)
        {
            _warpDestination = _playerBody.position;
            if (!_warpPending)
                _warpOrigin = _warpDestination - displacement;
            _warpFrame = Time.frameCount;
            _warpPending = true;
        }

        private void ApplyWarpWhenReady()
        {
            var displacement = _warpDestination - _warpOrigin;
            var renderedDisplacement = _player.transform.position - _warpOrigin;
            // The interpolated transform can still have the pre-warp pose after Rigidbody.position changes.
            if (Time.frameCount - _warpFrame < 2
                && Vector3.Dot(renderedDisplacement, displacement) < 0.5f * displacement.sqrMagnitude)
                return;

            _warpPending = false;
            ResetLookAhead();
            _camera.OnTargetObjectWarped(_follow, displacement);
            _camera.PreviousStateIsValid = false;
        }

        private void ResetLookAhead()
        {
            _lookAhead = Vector2.zero;
            _lookAheadVelocity = Vector2.zero;
        }

        private static float ClampToScreenRoom(float offset, float target, float min, float max)
        {
            return Mathf.Clamp(offset, Mathf.Min(0f, target - max), Mathf.Max(0f, target - min));
        }
    }
}
