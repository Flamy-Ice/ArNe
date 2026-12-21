using UnityEngine;

namespace ArNe.Player
{
    [DisallowMultipleComponent, RequireComponent(typeof(Rigidbody))]
    [DefaultExecutionOrder(-100)]
    [AddComponentMenu("ArNe/World/Moving Traversal Platform")]
    public sealed class MovingTraversalPlatform : MonoBehaviour
    {
        [SerializeField] private Vector2 _travel = new(3f, 0f);
        [SerializeField, Min(0.1f)] private float _period = 3f;

        private Rigidbody _body;
        private Vector3 _origin;
        private Vector3 _previousPosition;
        private float _elapsed;

        internal Vector3 Displacement { get; private set; }
        internal Vector2 Velocity { get; private set; }

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _body.isKinematic = true;
            _body.useGravity = false;
            _body.interpolation = RigidbodyInterpolation.Interpolate;
            _body.constraints = RigidbodyConstraints.FreezePositionZ | RigidbodyConstraints.FreezeRotation;
            _origin = _body.position;
        }

        private void OnEnable()
        {
            _previousPosition = _body.position;
            Displacement = Vector3.zero;
            Velocity = Vector2.zero;
        }

        private void OnDisable()
        {
            Displacement = Vector3.zero;
            Velocity = Vector2.zero;
        }

        private void FixedUpdate()
        {
            var dt = Time.fixedDeltaTime;
            var current = _body.position;
            // Queries see the committed pose from the preceding physics step.
            Displacement = current - _previousPosition;
            Velocity = (Vector2)Displacement / dt;
            _previousPosition = current;
            _elapsed = Mathf.Repeat(_elapsed + dt, _period);
            var fraction = (1f - Mathf.Cos(_elapsed * (2f * Mathf.PI / _period))) * 0.5f;
            _body.MovePosition(_origin + (Vector3)(_travel * fraction));
        }
    }
}
