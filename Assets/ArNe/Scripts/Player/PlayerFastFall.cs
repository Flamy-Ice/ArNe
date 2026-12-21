using UnityEngine;

namespace ArNe.Player
{
    [DisallowMultipleComponent, AddComponentMenu("ArNe/Player/Fast Fall")]
    public sealed class PlayerFastFall : PlayerMovementAbility
    {
        private protected override MovementAbilities Ability => MovementAbilities.FastFall;
    }
}
