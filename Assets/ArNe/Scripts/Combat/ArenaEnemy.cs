using UnityEngine;

namespace ArNe.Combat
{
    [DisallowMultipleComponent, RequireComponent(typeof(Rigidbody), typeof(Health))]
    [DefaultExecutionOrder(20)]
    [AddComponentMenu("ArNe/Combat/Arena Enemy")]
    public sealed class ArenaEnemy : MonoBehaviour
    {
        public enum Behavior { Dummy, Patrol, Striker }
        public enum Phase { Idle, Patrol, Approach, Windup, Recovery, Down, Blinded }

        [SerializeField] private PlayerMelee _player;
        [SerializeField] private Behavior _behavior;
        [SerializeField] private Vector2 _hurtSizeMeters = new(0.9f, 1.35f);
        [SerializeField, Min(0f)] private float _roamRadiusMeters = 2f;
        [SerializeField, Min(0f)] private float _speedMetersPerSecond = 2.2f;
        [SerializeField, Min(1)] private int _damage = 1;
        [SerializeField, Min(0.01f)] private float _detectionMeters = 5f;
        [SerializeField, Min(0.01f)] private float _startAttackMeters = 1.35f;
        [SerializeField, Min(0.01f)] private float _attackReachMeters = 1.8f;
        [SerializeField, Min(0.01f)] private float _attackHeightMeters = 1.3f;
        [SerializeField, Min(0f)] private float _windupSeconds = 0.52f;
        [SerializeField, Min(0f)] private float _recoverySeconds = 0.78f;
        [SerializeField, Min(0f)] private float _blindDurationMultiplier = 1f;
        [SerializeField] private Collider _solidBody;

        private const float BlindResistanceSeconds = 0.85f;
        private Rigidbody _body;
        private Vector3 _spawn;
        private Phase _phase;
        private float _patrolDirection = 1f;
        private double _phaseEndsAt;
        private bool _restoreInterpolation;
        private double _blindedUntil = double.NegativeInfinity;
        private double _blindReadyAt = double.NegativeInfinity;

        public Health Health { get; private set; }
        public Phase CurrentPhase => !Health.IsAlive ? Phase.Down
            : Time.timeAsDouble < _blindedUntil ? Phase.Blinded : _phase;
        public Bounds HurtBounds => new(
            _body.position + Vector3.up * (_hurtSizeMeters.y * 0.5f),
            new Vector3(_hurtSizeMeters.x, _hurtSizeMeters.y, 0.8f));
        public Bounds AttackBounds { get; private set; }
        public double LastStrikeAt { get; private set; } = double.NegativeInfinity;
        public bool IsResistingBlind(double now) => Health.IsAlive && now >= _blindedUntil && now < _blindReadyAt;

        private void Awake()
        {
            Health = GetComponent<Health>();
            _body = GetComponent<Rigidbody>();
            _spawn = _body.position;
            _body.useGravity = false;
            _body.isKinematic = true;
            _body.interpolation = RigidbodyInterpolation.Interpolate;
            if (_player == null && _behavior != Behavior.Dummy)
            {
                Debug.LogError("ArenaEnemy requires an assigned player for patrol or attack.", this);
                enabled = false;
            }
        }

        private void OnDisable()
        {
            if (_restoreInterpolation)
            {
                _body.interpolation = RigidbodyInterpolation.Interpolate;
                _restoreInterpolation = false;
            }
            ClearAttack();
        }

        private void FixedUpdate()
        {
            if (_restoreInterpolation)
            {
                _body.interpolation = RigidbodyInterpolation.Interpolate;
                _restoreInterpolation = false;
            }
            if (_solidBody != null && _solidBody.enabled != Health.IsAlive)
                _solidBody.enabled = Health.IsAlive;
            var now = Time.fixedTimeAsDouble;
            if (!Health.IsAlive || _behavior == Behavior.Dummy || now < _blindedUntil)
                return;
            if (!_player.Health.IsAlive)
            {
                ClearAttack();
                return;
            }

            var target = _player.HurtBounds;
            if (_behavior == Behavior.Patrol)
            {
                _phase = Phase.Patrol;
                if (HurtBounds.Intersects(target))
                    _player.Health.TryDamage(_damage, now);

                var endX = _spawn.x + _patrolDirection * _roamRadiusMeters;
                if (MoveTowards(endX))
                    _patrolDirection = -_patrolDirection;
                return;
            }

            UpdateStriker(target, now);
        }

        public void ResetEncounter()
        {
            Health.RestoreFull();
            ClearAttack();
            _blindedUntil = double.NegativeInfinity;
            _blindReadyAt = double.NegativeInfinity;
            _patrolDirection = 1f;
            _body.interpolation = RigidbodyInterpolation.None;
            _body.position = _spawn;
            _restoreInterpolation = true;
            if (_solidBody != null)
                _solidBody.enabled = true;
        }

        public bool TryBlind(double now, float durationSeconds)
        {
            var duration = durationSeconds * _blindDurationMultiplier;
            if (!isActiveAndEnabled || !Health.IsAlive || duration <= 0f || now < _blindReadyAt)
                return false;

            _blindedUntil = now + duration;
            _blindReadyAt = _blindedUntil + BlindResistanceSeconds;
            ClearAttack();
            return true;
        }

        private void ClearAttack()
        {
            _phase = Phase.Idle;
            _phaseEndsAt = 0d;
            LastStrikeAt = double.NegativeInfinity;
        }

        private void UpdateStriker(Bounds target, double now)
        {
            if (_phase == Phase.Windup)
            {
                if (now < _phaseEndsAt)
                    return;

                _phase = Phase.Recovery;
                _phaseEndsAt = now + _recoverySeconds;
                LastStrikeAt = now;
                if (AttackBounds.Intersects(target) && !_player.IsBlocked(HurtBounds.center, target.center))
                    _player.Health.TryDamage(_damage, now);
                return;
            }
            if (_phase == Phase.Recovery && now < _phaseEndsAt)
                return;

            var center = HurtBounds.center;
            var offset = target.center - center;
            if (Mathf.Abs(offset.x) > _detectionMeters || Mathf.Abs(offset.y) > _attackHeightMeters
                || _player.IsBlocked(center, target.center))
            {
                _phase = Phase.Idle;
                MoveTowards(_spawn.x);
                return;
            }

            if (Mathf.Abs(offset.x) <= _startAttackMeters
                && Mathf.Abs(offset.y) <= (_attackHeightMeters + target.size.y) * 0.5f)
            {
                _phase = Phase.Windup;
                _phaseEndsAt = now + _windupSeconds;
                AttackBounds = new Bounds(center + Vector3.right * (_attackReachMeters * 0.5f * Mathf.Sign(offset.x)),
                    new Vector3(_attackReachMeters, _attackHeightMeters, 0.8f));
                return;
            }

            _phase = Phase.Approach;
            MoveTowards(Mathf.Clamp(target.center.x, _spawn.x - _roamRadiusMeters, _spawn.x + _roamRadiusMeters));
        }

        private bool MoveTowards(float destinationX)
        {
            var position = _body.position;
            position.x = Mathf.MoveTowards(position.x, destinationX, _speedMetersPerSecond * Time.fixedDeltaTime);
            _body.MovePosition(position);
            return position.x == destinationX;
        }
    }
}
