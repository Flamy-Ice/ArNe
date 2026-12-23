using System;
using ArNe.Player;
using UnityEngine;

namespace ArNe.Combat
{
    [DisallowMultipleComponent, RequireComponent(typeof(PlayerMotor), typeof(Health))]
    [DefaultExecutionOrder(10)]
    [AddComponentMenu("ArNe/Combat/Player Melee")]
    public sealed class PlayerMelee : MonoBehaviour
    {
        [SerializeField] private ArenaEnemy[] _targets;
        [SerializeField] private LayerMask _blockingLayers;
        [SerializeField, Min(1)] private int _damage = 1;
        [SerializeField, Min(0.01f)] private float _reachMeters = 1.65f;
        [SerializeField, Min(0.01f)] private float _heightMeters = 0.9f;
        [SerializeField, Min(0f)] private float _recoverySeconds = 0.34f;
        [SerializeField, Min(0f)] private float _bufferSeconds = 0.10f;

        private PlayerMotor _motor;
        private Health _health;
        private Rigidbody _body;
        private CapsuleCollider _capsule;
        private PhysicsScene _physics;
        private ResonanceCombat _resonance;
        private double _requestedAt = double.NegativeInfinity;
        private double _readyAt;

        public Health Health => _health;
        public Bounds HurtBounds => new(_body.position + _capsule.center,
            new Vector3(_capsule.radius * 2f, _capsule.height, _capsule.radius * 2f));
        public Bounds LastAttackBounds { get; private set; }
        public double LastAttackAt { get; private set; } = double.NegativeInfinity;
        public double LastMeleeHitAt { get; private set; } = double.NegativeInfinity;
        internal ArenaEnemy[] Targets => _targets;
        internal LayerMask BlockingLayers => _blockingLayers;

        private void Awake()
        {
            _motor = GetComponent<PlayerMotor>();
            _health = GetComponent<Health>();
            _resonance = GetComponent<ResonanceCombat>();
            _body = GetComponent<Rigidbody>();
            _capsule = GetComponent<CapsuleCollider>();
            _physics = gameObject.scene.GetPhysicsScene();
            if (_targets == null || _targets.Length == 0 || _blockingLayers == 0)
            {
                Debug.LogError("PlayerMelee requires encounter targets and blocking layers.", this);
                enabled = false;
            }
        }

        private void OnDisable() => ResetAttack();

        private void FixedUpdate()
        {
            var now = Time.fixedTimeAsDouble;
            if (!_health.IsAlive || !_motor.isActiveAndEnabled || now - _requestedAt > _bufferSeconds)
            {
                CancelRequest();
                return;
            }
            var resonanceActive = _resonance != null && _resonance.isActiveAndEnabled;
            if (now < _readyAt || resonanceActive && !_resonance.CanStartMelee(now))
                return;

            CancelRequest();
            var damage = _damage;
            var recovery = _recoverySeconds;
            var reach = _reachMeters;
            if (resonanceActive)
            {
                _resonance.GetMeleeParameters(now, ref damage, ref recovery, ref reach);
                _resonance.OnMeleeStarted(now);
            }
            _readyAt = now + recovery;
            LastAttackAt = now;
            var origin = HurtBounds.center;
            LastAttackBounds = new Bounds(origin + Vector3.right * (reach * 0.5f * _motor.Facing),
                new Vector3(reach, _heightMeters, 0.8f));

            var hit = false;
            for (var index = 0; index < _targets.Length; index++)
            {
                var target = _targets[index];
                if (target == null || !target.isActiveAndEnabled || !target.Health.IsAlive
                    || Array.IndexOf(_targets, target, 0, index) >= 0)
                    continue;

                var hurtBounds = target.HurtBounds;
                if (LastAttackBounds.Intersects(hurtBounds) && !IsBlocked(origin, hurtBounds.center)
                    && target.Health.TryDamage(damage, now))
                    hit = true;
            }
            if (hit)
                LastMeleeHitAt = now;
            if (resonanceActive)
                _resonance.RecordMeleeResult(now, hit);
        }

        public void RequestAttack() => _requestedAt = Time.timeAsDouble;

        public void CancelRequest() => _requestedAt = double.NegativeInfinity;

        public void ResetAttack()
        {
            CancelRequest();
            _readyAt = 0d;
            LastAttackAt = double.NegativeInfinity;
            LastMeleeHitAt = double.NegativeInfinity;
        }

        internal bool IsBlocked(Vector3 from, Vector3 to)
        {
            var difference = to - from;
            var distance = difference.magnitude;
            return distance > 0f && _physics.Raycast(from, difference / distance, distance,
                _blockingLayers, QueryTriggerInteraction.Ignore);
        }
    }
}
