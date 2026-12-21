using UnityEngine;

namespace ArNe.Player
{
    [DisallowMultipleComponent, RequireComponent(typeof(PlayerMotor))]
    [AddComponentMenu("ArNe/Player/Movement Presentation")]
    public sealed class PlayerMovementPresentation : MonoBehaviour
    {
        [SerializeField] private Transform _silhouette;
        [SerializeField] private TrailRenderer _dashTrail;

        private PlayerMotor _motor;
        private Vector3 _standingScale;
        private float _standingHeight;
        private float _shownHeight;
        private float _shownFacing = 1f;

        private void Awake()
        {
            _motor = GetComponent<PlayerMotor>();
            if (_silhouette == null || _silhouette.parent != transform)
            {
                Debug.LogError("Movement presentation requires a silhouette parented to the player.", this);
                enabled = false;
                return;
            }
            _standingScale = _silhouette.localScale;
            _standingHeight = GetComponent<CapsuleCollider>().height;
            _shownHeight = _standingHeight;
        }

        private void OnEnable() => _motor.Warped += OnWarp;

        private void OnDisable()
        {
            if (_motor != null)
                _motor.Warped -= OnWarp;
            OnWarp(Vector3.zero);
        }

        private void LateUpdate()
        {
            var height = _motor.CapsuleHeight;
            if (_shownHeight != height || _shownFacing != _motor.Facing)
            {
                _shownHeight = height;
                _shownFacing = _motor.Facing;
                var previous = _silhouette.localPosition;
                _silhouette.localPosition = new Vector3(previous.x, height * 0.5f, previous.z);
                _silhouette.localScale = new Vector3(_standingScale.x * _shownFacing,
                    _standingScale.y * height / _standingHeight, _standingScale.z);
            }
            if (_dashTrail != null)
                _dashTrail.emitting = _motor.IsDashing;
        }

        private void OnWarp(Vector3 displacement)
        {
            if (_dashTrail == null)
                return;
            _dashTrail.emitting = false;
            _dashTrail.Clear();
        }
    }
}
