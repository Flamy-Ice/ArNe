using UnityEngine;

namespace ArNe.Player
{
    [DisallowMultipleComponent, AddComponentMenu("ArNe/Player/Dash")]
    public sealed class PlayerDash : PlayerMovementAbility
    {
        private protected override MovementAbilities Ability => MovementAbilities.Dash;
    }
}
