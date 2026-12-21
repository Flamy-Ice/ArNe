using UnityEngine;

namespace ArNe.Player
{
    [DisallowMultipleComponent, AddComponentMenu("ArNe/Player/Crouch")]
    public sealed class PlayerCrouch : PlayerMovementAbility
    {
        private protected override MovementAbilities Ability => MovementAbilities.Crouch;
    }
}
