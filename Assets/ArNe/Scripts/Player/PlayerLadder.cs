using UnityEngine;

namespace ArNe.Player
{
    [DisallowMultipleComponent, AddComponentMenu("ArNe/Player/Ladder")]
    public sealed class PlayerLadder : PlayerMovementAbility
    {
        private protected override MovementAbilities Ability => MovementAbilities.Ladder;
    }
}
