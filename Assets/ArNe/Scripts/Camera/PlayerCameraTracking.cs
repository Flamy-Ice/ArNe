using ArNe.Player;
using Unity.Cinemachine;
using UnityEngine;

namespace ArNe.Cameras
{
    [DisallowMultipleComponent, RequireComponent(typeof(CinemachineCamera))]
    [AddComponentMenu("ArNe/Camera/Player Camera Tracking")]
    public sealed class PlayerCameraTracking : MonoBehaviour
    {
        [SerializeField] private PlayerMotor _player;
        private CinemachineCamera _camera;

        private void Awake()
        {
            _camera = GetComponent<CinemachineCamera>();
            var follow = _camera.Follow;
            if (_player == null || follow == null || !follow.IsChildOf(_player.transform))
            {
                Debug.LogError("PlayerCameraTracking requires a target on the tracked player.", this);
                enabled = false;
            }
        }

        private void OnEnable() => _player.Warped += OnWarp;

        private void OnDisable()
        {
            if (_player != null)
                _player.Warped -= OnWarp;
        }

        private void OnWarp(Vector3 displacement)
        {
            _camera.OnTargetObjectWarped(_camera.Follow, displacement);
            _camera.PreviousStateIsValid = false;
        }
    }
}
