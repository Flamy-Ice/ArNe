using UnityEngine;

namespace ArNe.Player
{
    [DisallowMultipleComponent, AddComponentMenu("ArNe/Player/Walk")]
    public sealed class PlayerWalk : PlayerMovementAbility
    {
        private protected override MovementAbilities Ability => MovementAbilities.Walk;
    }
}
