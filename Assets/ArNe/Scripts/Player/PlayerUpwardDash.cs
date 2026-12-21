using UnityEngine;

namespace ArNe.Player
{
    [DisallowMultipleComponent, AddComponentMenu("ArNe/Player/Upward Dash")]
    public sealed class PlayerUpwardDash : PlayerMovementAbility
    {
        private protected override MovementAbilities Ability => MovementAbilities.UpwardDash;
    }
}
