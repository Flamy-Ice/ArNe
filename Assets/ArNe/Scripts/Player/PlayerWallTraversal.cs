using UnityEngine;

namespace ArNe.Player
{
    [DisallowMultipleComponent, AddComponentMenu("ArNe/Player/Wall Traversal")]
    public sealed class PlayerWallTraversal : PlayerMovementAbility
    {
        private protected override MovementAbilities Ability => MovementAbilities.Wall;
    }
}
