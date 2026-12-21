using System;
using UnityEngine;

namespace ArNe.Player
{
    [Flags]
    internal enum MovementAbilities
    {
        Walk = 1, Sprint = 2, Jump = 4, Dash = 8, Crouch = 16, Slide = 32,
        Ledges = 64, Wall = 128, FastFall = 256, UpwardDash = 512, PlatformDrop = 1024, Ladder = 2048
    }

    [RequireComponent(typeof(PlayerMotor))]
    public abstract class PlayerMovementAbility : MonoBehaviour
    {
        private PlayerMotor _motor;
        private protected abstract MovementAbilities Ability { get; }

        protected void Awake() => _motor = GetComponent<PlayerMotor>();
        protected void OnEnable() => _motor.SetAbility(Ability, true);
        protected void OnDisable() => _motor.SetAbility(Ability, false);
    }
}
