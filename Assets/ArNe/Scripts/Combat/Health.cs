using System;
using ArNe.Player;
using UnityEngine;

namespace ArNe.Combat
{
    [DisallowMultipleComponent]
    [AddComponentMenu("ArNe/Combat/Health")]
    public sealed class Health : MonoBehaviour
    {
        [SerializeField, Min(1)] private int _maximum = 3;
        [SerializeField, Min(0f)] private float _protectionSeconds;

        private double _protectedUntil;
        private double _vulnerableUntil;
        private int _vulnerabilityBonusDamage;
        private ResonanceCombat _resonance;

        public int Maximum => Mathf.Max(1, _maximum);
        public int Current { get; private set; }
        public bool IsAlive => Current > 0;
        public double LastDamageAt { get; private set; }

        private void Awake()
        {
            _resonance = GetComponent<ResonanceCombat>();
            RestoreFull();
        }

        public bool IsProtected(double simulationTime) => IsAlive &&
            (simulationTime < _protectedUntil || (_resonance != null && _resonance.IsDashProtected));

        public bool IsVulnerable(double simulationTime) => IsAlive && simulationTime < _vulnerableUntil;

        public bool TryDamage(int amount, double simulationTime) =>
            TryDamage(amount, simulationTime, selfInflicted: false);

        internal bool TrySelfDamage(int amount, double simulationTime) =>
            TryDamage(amount, simulationTime, selfInflicted: true);

        private bool TryDamage(int amount, double simulationTime, bool selfInflicted)
        {
            if (!isActiveAndEnabled || !IsAlive || amount <= 0 || IsProtected(simulationTime))
                return false;

            var resolved = (long)amount;
            if (!selfInflicted && _resonance != null && _resonance.Mode == ResonanceMode.Anger)
                resolved += (resolved + 1) / 2;
            if (IsVulnerable(simulationTime))
                resolved += _vulnerabilityBonusDamage;
            Current -= (int)Math.Min(resolved, Current);
            LastDamageAt = simulationTime;
            _protectedUntil = simulationTime + _protectionSeconds;
            return true;
        }

        public void ApplyVulnerability(double now, float durationSeconds, int bonusDamage = 1)
        {
            if (!IsAlive || durationSeconds <= 0f || bonusDamage <= 0)
                return;

            _vulnerabilityBonusDamage = IsVulnerable(now) ? Math.Max(_vulnerabilityBonusDamage, bonusDamage) : bonusDamage;
            _vulnerableUntil = Math.Max(_vulnerableUntil, now + durationSeconds);
        }

        public bool TrySpend(int amount)
        {
            if (!isActiveAndEnabled || amount <= 0 || Current <= amount)
                return false;

            Current -= amount;
            return true;
        }

        public bool TryHeal(int amount)
        {
            if (!isActiveAndEnabled || !IsAlive || amount <= 0 || Current >= Maximum)
                return false;

            Current += Mathf.Min(amount, Maximum - Current);
            return true;
        }

        public void RestoreFull()
        {
            Current = Maximum;
            LastDamageAt = double.NegativeInfinity;
            _protectedUntil = double.NegativeInfinity;
            _vulnerableUntil = double.NegativeInfinity;
            _vulnerabilityBonusDamage = 0;
        }
    }
}
