using UnityEngine;

namespace ArNe.Player
{
    [DisallowMultipleComponent, AddComponentMenu("ArNe/Player/Jump")]
    public sealed class PlayerJump : PlayerMovementAbility
    {
        private protected override MovementAbilities Ability => MovementAbilities.Jump;
    }
}
