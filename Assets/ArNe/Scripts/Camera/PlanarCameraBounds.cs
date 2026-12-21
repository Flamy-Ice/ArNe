using Unity.Cinemachine;
using UnityEngine;

namespace ArNe.Cameras
{
    [DisallowMultipleComponent]
    [AddComponentMenu("ArNe/Camera/Planar Camera Bounds")]
    public sealed class PlanarCameraBounds : CinemachineExtension
    {
        [SerializeField, Tooltip("World-space rectangle on Z = 0 for a camera facing +Z.")]
        private Rect _worldBounds = new(-24f, -3f, 48f, 14f);

        protected override void PostPipelineStageCallback(
            CinemachineVirtualCameraBase virtualCamera,
            CinemachineCore.Stage stage,
            ref CameraState state,
            float deltaTime)
        {
            if (stage != CinemachineCore.Stage.Finalize || state.Lens.Orthographic)
                return;

            var position = state.GetCorrectedPosition();
            if (position.z >= 0f)
                return;

            var halfHeight = -position.z * Mathf.Tan(state.Lens.FieldOfView * Mathf.Deg2Rad * 0.5f);
            var halfWidth = halfHeight * state.Lens.Aspect;

            // Correct the output without pulling the composer's tracking history against the bounds.
            state.PositionCorrection += new Vector3(
                ClampAxis(position.x, _worldBounds.xMin, _worldBounds.xMax, halfWidth) - position.x,
                ClampAxis(position.y, _worldBounds.yMin, _worldBounds.yMax, halfHeight) - position.y,
                0f);
        }

        private static float ClampAxis(float position, float min, float max, float halfExtent)
        {
            return max - min <= 2f * halfExtent
                ? (min + max) * 0.5f
                : Mathf.Clamp(position, min + halfExtent, max - halfExtent);
        }

        private void OnDrawGizmosSelected()
        {
            var previousColor = Gizmos.color;
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireCube(
                new Vector3(_worldBounds.center.x, _worldBounds.center.y, 0f),
                new Vector3(_worldBounds.width, _worldBounds.height, 0f));
            Gizmos.color = previousColor;
        }
    }
}
