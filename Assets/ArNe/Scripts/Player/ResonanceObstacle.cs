using UnityEngine;

namespace ArNe.Player
{
    [DisallowMultipleComponent, RequireComponent(typeof(BoxCollider), typeof(Rigidbody))]
    [AddComponentMenu("ArNe/Player/Resonance Obstacle")]
    public sealed class ResonanceObstacle : MonoBehaviour
    {
        [SerializeField] private bool _breakable;
        [SerializeField] private GameObject _visual;
        [SerializeField] private LayerMask _blockingLayers;

        private const float ClearanceMeters = 0.015f;
        private readonly RaycastHit[] _hits = new RaycastHit[12];
        private Rigidbody _body;
        private BoxCollider _box;
        private PhysicsScene _physics;
        private Vector3 _spawn;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _box = GetComponent<BoxCollider>();
            _physics = gameObject.scene.GetPhysicsScene();
            _spawn = _body.position;
            if (!_body.isKinematic || _box.isTrigger || _visual == null || _visual == gameObject
                || (!_breakable && _blockingLayers == 0))
            {
                Debug.LogError("ResonanceObstacle requires a kinematic box, child visual and push blocking layers.", this);
                enabled = false;
            }
        }

        internal bool TryReact(Vector2 remaining)
        {
            if (!isActiveAndEnabled || !_box.enabled || Mathf.Abs(remaining.x) <= ClearanceMeters)
                return false;
            if (_breakable)
            {
                _box.enabled = false;
                _visual.SetActive(false);
                return true;
            }

            var direction = Vector3.right * Mathf.Sign(remaining.x);
            var distance = Mathf.Abs(remaining.x) + ClearanceMeters;
            var bounds = _box.bounds;
            var extents = bounds.extents;
            extents.y = Mathf.Max(0.01f, extents.y - ClearanceMeters);
            var count = _physics.BoxCast(bounds.center, extents, direction, _hits, Quaternion.identity,
                distance, _blockingLayers, QueryTriggerInteraction.Ignore);
            if (count == _hits.Length)
                return false;
            for (var index = 0; index < count; index++)
            {
                if (_hits[index].collider != _box)
                    distance = Mathf.Min(distance, _hits[index].distance - ClearanceMeters);
            }
            if (distance <= ClearanceMeters)
                return false;

            // The player's sweep is repeated immediately against the new box position.
            _body.position += direction * distance;
            return true;
        }

        public void ResetObstacle()
        {
            _body.position = _spawn;
            _box.enabled = true;
            _visual.SetActive(true);
        }
    }
}
