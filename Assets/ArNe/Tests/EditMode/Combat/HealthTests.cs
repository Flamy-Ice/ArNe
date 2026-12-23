using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ArNe.Combat.Tests
{
    public sealed class HealthTests
    {
        private GameObject _actor;
        private Health _health;

        [SetUp]
        public void SetUp()
        {
            _actor = new GameObject("Health test actor");
            _health = _actor.AddComponent<Health>();
            using var settings = new SerializedObject(_health);
            settings.FindProperty("_maximum").intValue = 5;
            settings.FindProperty("_protectionSeconds").floatValue = 0.5f;
            settings.ApplyModifiedPropertiesWithoutUndo();
            _health.RestoreFull();
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_actor);

        [Test]
        public void DamageClampsAtZeroAndDeadActorRejectsDamageAndHealing()
        {
            Assert.That(_health.TryDamage(int.MaxValue, 1d), Is.True);
            Assert.That(_health.Current, Is.Zero);
            Assert.That(_health.IsAlive, Is.False);
            Assert.That(_health.TryDamage(1, 2d), Is.False);
            Assert.That(_health.TryHeal(1), Is.False);
            Assert.That(_health.LastDamageAt, Is.EqualTo(1d));
        }

        [Test]
        public void ProtectionRejectsAdditionalDamageUntilTheExactExpiry()
        {
            Assert.That(_health.TryDamage(1, 1d), Is.True);
            Assert.That(_health.TryDamage(1, 1d), Is.False);
            Assert.That(_health.TryDamage(1, 1.49d), Is.False);
            Assert.That(_health.Current, Is.EqualTo(4));
            Assert.That(_health.TryDamage(1, 1.5d), Is.True);
            Assert.That(_health.Current, Is.EqualTo(3));
        }

        [Test]
        public void HealingCapsAtMaximumAndPreservesCurrentProtection()
        {
            _health.TryDamage(2, 1d);

            Assert.That(_health.TryHeal(int.MaxValue), Is.True);
            Assert.That(_health.Current, Is.EqualTo(5));
            Assert.That(_health.TryHeal(1), Is.False);
            Assert.That(_health.TryDamage(1, 1.25d), Is.False);
        }

        [Test]
        public void ResetClearsProtectionAndLastDamage()
        {
            _health.TryDamage(1, 1d);
            _health.RestoreFull();

            Assert.That(_health.Current, Is.EqualTo(5));
            Assert.That(_health.LastDamageAt, Is.EqualTo(double.NegativeInfinity));
            Assert.That(_health.TryDamage(1, 1.1d), Is.True);
        }

        [Test]
        public void NonPositiveAmountsLeaveHealthAndProtectionUnchanged()
        {
            Assert.That(_health.TryDamage(0, 1d), Is.False);
            Assert.That(_health.TryDamage(-1, 1d), Is.False);
            Assert.That(_health.TryHeal(-1), Is.False);
            Assert.That(_health.Current, Is.EqualTo(5));
            Assert.That(_health.IsProtected(1d), Is.False);
        }

        [Test]
        public void VulnerabilityAddsDamageUntilExpiryAndDoesNotStack()
        {
            _health.ApplyVulnerability(1d, 1f);
            _health.ApplyVulnerability(1.1d, 0.2f);

            Assert.That(_health.TryDamage(1, 1.2d), Is.True);
            Assert.That(_health.Current, Is.EqualTo(3));
            Assert.That(_health.IsVulnerable(1.99d), Is.True);
            Assert.That(_health.TryDamage(1, 2d), Is.True);
            Assert.That(_health.Current, Is.EqualTo(2));
            _health.RestoreFull();
            Assert.That(_health.IsVulnerable(1.2d), Is.False);
        }

        [Test]
        public void SpendingHealthBypassesProtectionWithoutBeingLethal()
        {
            _health.TryDamage(1, 1d);

            Assert.That(_health.TrySpend(3), Is.True);
            Assert.That(_health.Current, Is.EqualTo(1));
            Assert.That(_health.IsProtected(1.1d), Is.True);
            Assert.That(_health.TrySpend(1), Is.False);
            Assert.That(_health.Current, Is.EqualTo(1));
            Assert.That(_health.LastDamageAt, Is.EqualTo(1d));
        }

        [Test]
        public void ConfiguredVulnerabilityBonusAppliesOnceAndExpires()
        {
            _health.ApplyVulnerability(1d, 1f, 3);
            _health.ApplyVulnerability(1.1d, 0.3f, 3);

            Assert.That(_health.TryDamage(1, 1.2d), Is.True);
            Assert.That(_health.Current, Is.EqualTo(1));
            Assert.That(_health.IsVulnerable(2d), Is.False);
            Assert.That(_health.TryDamage(1, 2d), Is.True);
            Assert.That(_health.IsAlive, Is.False);
        }
    }
}
