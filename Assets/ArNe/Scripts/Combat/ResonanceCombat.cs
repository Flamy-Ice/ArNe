using System;
using ArNe.Player;
using UnityEngine;

namespace ArNe.Combat
{
    [DisallowMultipleComponent, RequireComponent(typeof(PlayerMelee))]
    [DefaultExecutionOrder(15)]
    [AddComponentMenu("ArNe/Combat/Resonance Combat")]
    public sealed class ResonanceCombat : MonoBehaviour
    {
        public enum ProjectileKind { Blast, Bomb, Blind, Burst }

        private struct Projectile
        {
            public bool Active;
            public ProjectileKind Kind;
            public Vector3 Position;
            public Vector3 Velocity;
            public float Radius;
            public int Damage;
            public double ExpiresAt;
        }

        private const float ComboSeconds = 0.98f;
        private const int MaximumCombo = 3;
        private const float BlastTapSeconds = 0.08f;
        private const float BlastChargeSeconds = 0.55f;
        private const float BlindSeconds = 1.05f;
        private const float VulnerableSeconds = 1.9f;
        private const int VulnerabilityBonusDamage = 3;
        private const int LandingHealthCost = 12;
        private const float BurstIntervalSeconds = 0.09f;
        private const int BurstDamage = 6;
        private const float LandingRadiusMeters = 2.2f;
        private const float BombRadiusMeters = 2.45f;
        private const double CrossAttackRecoverySeconds = 0.12d;
        private const double RangedBufferSeconds = 0.16d;

        [SerializeField, Min(0f)] private float _modeSwitchCooldownSeconds = 0.30f;

        private readonly Projectile[] _projectiles = new Projectile[12];
        private PlayerMelee _melee;
        private PlayerMotor _motor;
        private PhysicsScene _physics;
        private double _comboExpiresAt;
        private double _comboDamageAt;
        private double _rangedPressAt = double.NegativeInfinity;
        private double _rangedReleaseAt = double.NegativeInfinity;
        private double _chargeStartedAt = double.NegativeInfinity;
        private double _rangedReadyAt;
        private double _meleeReadyAt;
        private double _modeSwitchReadyAt;
        private int _combo;
        private int _burstRemaining;
        private float _burstFacing;
        private double _nextBurstAt;
        private double _handledLandingAt = double.NegativeInfinity;

        public ResonanceMode Mode => _motor != null ? _motor.Resonance : ResonanceMode.Neutral;
        public bool IsModeSwitchCoolingDown => Time.timeAsDouble < _modeSwitchReadyAt;
        public bool CanSwitchMode => isActiveAndEnabled && _melee.Health.IsAlive && !IsModeSwitchCoolingDown
            && !_motor.IsDashing && !_motor.IsAngerDropping;
        public bool IsDashProtected => isActiveAndEnabled && _motor != null && _motor.IsResonanceInvulnerable;
        public bool IsRangedCharging => !double.IsNegativeInfinity(_chargeStartedAt);
        public int Combo => Time.timeAsDouble <= _comboExpiresAt && _melee.Health.LastDamageAt == _comboDamageAt ? _combo : 0;
        public float RangedCharge => IsRangedCharging
            ? BlastChargeAt(Time.timeAsDouble)
            : 0f;
        public int ProjectileCapacity => _projectiles.Length;
        public double LastImpactAt { get; private set; } = double.NegativeInfinity;
        public Vector3 LastImpactPosition { get; private set; }
        public float LastImpactRadius { get; private set; }
        public ResonanceMode LastImpactMode { get; private set; }
        public bool LastImpactHit { get; private set; }
        public double LastBombSelfDamageAt { get; private set; } = double.NegativeInfinity;
        public double LastLandingImpactAt { get; private set; } = double.NegativeInfinity;
        public double LastLandingRefusedAt { get; private set; } = double.NegativeInfinity;

        private void Awake()
        {
            _melee = GetComponent<PlayerMelee>();
            _motor = GetComponent<PlayerMotor>();
            _physics = gameObject.scene.GetPhysicsScene();
        }

        private void OnDisable()
        {
            ClearActions();
            if (_motor != null)
                _motor.SetResonance(ResonanceMode.Neutral);
        }

        private void FixedUpdate()
        {
            if (!_melee.isActiveAndEnabled || !_melee.Health.IsAlive)
            {
                ClearActions();
                return;
            }

            var now = Time.fixedTimeAsDouble;
            if (_motor.LastAngerLandingAt > _handledLandingAt)
            {
                _handledLandingAt = _motor.LastAngerLandingAt;
                if (Mode == ResonanceMode.Anger)
                {
                    if (_melee.Health.TrySpend(LandingHealthCost))
                    {
                        LastLandingImpactAt = now;
                        var center = _motor.LastAngerLandingPosition + Vector3.up * 0.1f;
                        ApplyArea(center, LandingRadiusMeters, 26, true, now);
                    }
                    else
                    {
                        LastLandingRefusedAt = now;
                    }
                }
            }
            StepProjectiles(now);
            StepRanged(now);
        }

        public void SelectMode(ResonanceMode mode)
        {
            var previous = Mode;
            if (previous == mode || !CanSwitchMode)
                return;

            _motor.SetResonance(mode);
            if (previous != ResonanceMode.Neutral)
                _modeSwitchReadyAt = Time.timeAsDouble + _modeSwitchCooldownSeconds;
            _combo = 0;
            CancelRangedInput();
            _burstRemaining = 0;
            _melee.CancelRequest();
        }

        public void RequestRangedPress(double time) => _rangedPressAt = time;

        public void RequestRangedRelease(double time) => _rangedReleaseAt = time;

        public void CancelRangedInput()
        {
            _rangedPressAt = double.NegativeInfinity;
            _rangedReleaseAt = double.NegativeInfinity;
            _chargeStartedAt = double.NegativeInfinity;
        }

        public void ResetResonance(ResonanceMode mode)
        {
            ClearActions();
            _motor.SetResonance(mode);
            _handledLandingAt = double.NegativeInfinity;
            _rangedReadyAt = 0d;
            _meleeReadyAt = 0d;
            _modeSwitchReadyAt = 0d;
            LastImpactAt = double.NegativeInfinity;
            LastBombSelfDamageAt = double.NegativeInfinity;
            LastLandingImpactAt = double.NegativeInfinity;
            LastLandingRefusedAt = double.NegativeInfinity;
        }

        internal bool CanStartMelee(double now) => !IsRangedCharging && now >= _meleeReadyAt;

        internal void OnMeleeStarted(double now) =>
            _rangedReadyAt = Math.Max(_rangedReadyAt, now + CrossAttackRecoverySeconds);

        public bool TryGetProjectile(int index, out Vector3 position, out float radius, out ProjectileKind kind)
        {
            ref var shot = ref _projectiles[index];
            position = shot.Position;
            radius = shot.Radius;
            kind = shot.Kind;
            return shot.Active;
        }

        internal void GetMeleeParameters(double now, ref int damage, ref float recovery, ref float reach)
        {
            switch (Mode)
            {
                case ResonanceMode.Inspiration:
                    var step = now <= _comboExpiresAt && _melee.Health.LastDamageAt == _comboDamageAt ? _combo : 0;
                    damage = step switch { 1 => 15, 2 => 19, 3 => 24, _ => 12 };
                    recovery = 0.32f;
                    break;
                case ResonanceMode.Anger:
                    damage = 24;
                    recovery = 0.60f;
                    reach = 1.95f;
                    break;
                case ResonanceMode.Sadness:
                    damage = 10;
                    recovery = 0.34f;
                    break;
                case ResonanceMode.Frustration:
                    damage = 8;
                    recovery = 0.19f;
                    reach = 1.5f;
                    break;
            }
        }

        internal void RecordMeleeResult(double now, bool hit)
        {
            if (Mode != ResonanceMode.Inspiration)
                return;
            if (!hit)
            {
                _combo = 0;
                return;
            }

            var previous = now <= _comboExpiresAt && _melee.Health.LastDamageAt == _comboDamageAt ? _combo : 0;
            _combo = previous == MaximumCombo ? 0 : previous + 1;
            _comboDamageAt = _melee.Health.LastDamageAt;
            _comboExpiresAt = now + ComboSeconds;
        }

        private void ClearActions()
        {
            CancelRangedInput();
            _combo = 0;
            _burstRemaining = 0;
            Array.Clear(_projectiles, 0, _projectiles.Length);
        }

        private void StepRanged(double now)
        {
            if (_burstRemaining > 0 && now >= _nextBurstAt)
            {
                Spawn(ProjectileKind.Burst, _burstFacing, BurstDamage, now);
                _burstRemaining--;
                _nextBurstAt += BurstIntervalSeconds;
            }

            if (now - _rangedPressAt > RangedBufferSeconds)
                _rangedPressAt = double.NegativeInfinity;

            if (!double.IsNegativeInfinity(_rangedPressAt) && now >= _rangedReadyAt)
            {
                var pressedAt = _rangedPressAt;
                _rangedPressAt = double.NegativeInfinity;
                switch (Mode)
                {
                    case ResonanceMode.Inspiration:
                        _chargeStartedAt = pressedAt;
                        break;
                    case ResonanceMode.Anger:
                        Fire(ProjectileKind.Bomb, 32, now, 1.2d);
                        break;
                    case ResonanceMode.Sadness:
                        Fire(ProjectileKind.Blind, 0, now, 1.80d);
                        break;
                    case ResonanceMode.Frustration:
                        _burstFacing = _motor.Facing;
                        Fire(ProjectileKind.Burst, BurstDamage, now, 0.60d);
                        _burstRemaining = 2;
                        _nextBurstAt = now + BurstIntervalSeconds;
                        break;
                }
            }

            if (!double.IsNegativeInfinity(_rangedReleaseAt) && double.IsNegativeInfinity(_rangedPressAt))
            {
                if (IsRangedCharging)
                {
                    var charge = BlastChargeAt(_rangedReleaseAt);
                    Fire(ProjectileKind.Blast, Mathf.RoundToInt(Mathf.Lerp(9f, 28f, charge)),
                        now, Mathf.Lerp(0.38f, 0.24f, charge), charge);
                }
                _rangedReleaseAt = double.NegativeInfinity;
                _chargeStartedAt = double.NegativeInfinity;
            }
        }

        private float BlastChargeAt(double time) =>
            Mathf.InverseLerp(BlastTapSeconds, BlastChargeSeconds, (float)(time - _chargeStartedAt));

        private void Fire(ProjectileKind kind, int damage, double now, double recoverySeconds, float charge = 0f)
        {
            Spawn(kind, _motor.Facing, damage, now, charge);
            _rangedReadyAt = now + recoverySeconds;
            _meleeReadyAt = now + CrossAttackRecoverySeconds;
        }

        private void Spawn(ProjectileKind kind, float facing, int damage, double now, float charge = 0f)
        {
            var slot = Array.FindIndex(_projectiles, static shot => !shot.Active);
            if (slot < 0)
                return;
            var bomb = kind == ProjectileKind.Bomb;
            var speed = bomb ? 8f : kind == ProjectileKind.Burst ? 24f : 19f;
            _projectiles[slot] = new Projectile
            {
                Active = true,
                Kind = kind,
                Position = _melee.HurtBounds.center,
                Velocity = new Vector3(facing * speed, bomb ? 6.2f : 0f, 0f),
                Radius = kind == ProjectileKind.Blast ? Mathf.Lerp(0.13f, 0.29f, charge) : bomb ? 0.20f : 0.12f,
                Damage = damage,
                ExpiresAt = now + (bomb ? 0.85d : 0.65d)
            };
        }

        private void StepProjectiles(double now)
        {
            var dt = Time.fixedDeltaTime;
            for (var index = 0; index < _projectiles.Length; index++)
            {
                ref var shot = ref _projectiles[index];
                if (!shot.Active)
                    continue;
                if (now >= shot.ExpiresAt)
                {
                    if (shot.Kind == ProjectileKind.Bomb)
                        DetonateBomb(shot, now);
                    shot.Active = false;
                    continue;
                }
                if (shot.Kind == ProjectileKind.Bomb)
                    shot.Velocity.y -= 16f * dt;
                var motion = shot.Velocity * dt;
                var length = motion.magnitude;
                var ray = new Ray(shot.Position, motion / length);
                var blocked = _physics.SphereCast(ray.origin, shot.Radius, ray.direction, out var surface, length,
                    _melee.BlockingLayers, QueryTriggerInteraction.Ignore);
                var hitDistance = blocked ? surface.distance : length;
                ArenaEnemy target = null;
                foreach (var enemy in _melee.Targets)
                {
                    if (!IsValidTarget(enemy))
                        continue;
                    var bounds = enemy.HurtBounds;
                    bounds.Expand(shot.Radius * 2f);
                    if (bounds.Contains(ray.origin))
                    {
                        if (hitDistance > 0f || (!blocked && target == null))
                        {
                            hitDistance = 0f;
                            target = enemy;
                        }
                    }
                    else if (bounds.IntersectRay(ray, out var distance) && distance < hitDistance)
                    {
                        hitDistance = distance;
                        target = enemy;
                    }
                }

                shot.Position = ray.GetPoint(hitDistance);
                if (target == null && !blocked)
                    continue;

                if (shot.Kind == ProjectileKind.Bomb)
                    DetonateBomb(shot, now);
                else
                {
                    var hit = target != null && (shot.Kind == ProjectileKind.Blind
                        ? target.TryBlind(now, BlindSeconds)
                        : target.Health.TryDamage(shot.Damage, now));
                    var mode = shot.Kind == ProjectileKind.Blind ? ResonanceMode.Sadness
                        : shot.Kind == ProjectileKind.Burst ? ResonanceMode.Frustration : ResonanceMode.Inspiration;
                    RecordImpact(shot.Position, shot.Radius * 1.65f, mode, hit, now);
                }
                shot.Active = false;
            }
        }

        private void DetonateBomb(in Projectile bomb, double now)
        {
            ApplyArea(bomb.Position, BombRadiusMeters, bomb.Damage, false, now);
            if (IsInArea(_melee.HurtBounds, bomb.Position, BombRadiusMeters)
                && _melee.Health.TrySelfDamage(bomb.Damage, now))
                LastBombSelfDamageAt = now;
        }

        private bool IsInArea(Bounds bounds, Vector3 center, float radius) =>
            bounds.SqrDistance(center) <= radius * radius && !_melee.IsBlocked(center, bounds.center);

        private void ApplyArea(Vector3 center, float radius, int damage, bool vulnerable, double now)
        {
            var hit = false;
            var targets = _melee.Targets;
            for (var index = 0; index < targets.Length; index++)
            {
                var target = targets[index];
                if (!IsValidTarget(target) || Array.IndexOf(targets, target, 0, index) >= 0)
                    continue;
                if (!IsInArea(target.HurtBounds, center, radius))
                    continue;
                if (!target.Health.TryDamage(damage, now))
                    continue;

                hit = true;
                if (vulnerable)
                    target.Health.ApplyVulnerability(now, VulnerableSeconds, VulnerabilityBonusDamage);
            }
            RecordImpact(center, radius, ResonanceMode.Anger, hit, now);
        }

        private void RecordImpact(Vector3 position, float radius, ResonanceMode mode, bool hit, double now)
        {
            LastImpactAt = now;
            LastImpactPosition = position;
            LastImpactRadius = radius;
            LastImpactMode = mode;
            LastImpactHit = hit;
        }

        private static bool IsValidTarget(ArenaEnemy enemy) =>
            enemy != null && enemy.isActiveAndEnabled && enemy.Health.IsAlive;
    }
}
