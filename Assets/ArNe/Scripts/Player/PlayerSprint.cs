using UnityEngine;

namespace ArNe.Player
{
    [DisallowMultipleComponent, AddComponentMenu("ArNe/Player/Sprint")]
    public sealed class PlayerSprint : PlayerMovementAbility
    {
        private protected override MovementAbilities Ability => MovementAbilities.Sprint;
    }
}
