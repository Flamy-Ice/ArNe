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

        public int Maximum => Mathf.Max(1, _maximum);
        public int Current { get; private set; }
        public bool IsAlive => Current > 0;
        public double LastDamageAt { get; private set; }

        private void Awake() => RestoreFull();

        public bool IsProtected(double simulationTime) => IsAlive && simulationTime < _protectedUntil;

        public bool TryDamage(int amount, double simulationTime)
        {
            if (!isActiveAndEnabled || !IsAlive || amount <= 0 || IsProtected(simulationTime))
                return false;

            Current -= Mathf.Min(amount, Current);
            LastDamageAt = simulationTime;
            _protectedUntil = simulationTime + _protectionSeconds;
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
        }
    }
}
