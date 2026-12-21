using UnityEngine;

namespace ArNe.Player
{
    [DisallowMultipleComponent, AddComponentMenu("ArNe/Player/Ledge Traversal")]
    public sealed class PlayerLedgeTraversal : PlayerMovementAbility
    {
        private protected override MovementAbilities Ability => MovementAbilities.Ledges;
    }
}
