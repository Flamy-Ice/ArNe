using UnityEngine;

namespace ArNe.Player
{
    [DisallowMultipleComponent, AddComponentMenu("ArNe/Player/Slide")]
    public sealed class PlayerSlide : PlayerMovementAbility
    {
        private protected override MovementAbilities Ability => MovementAbilities.Slide;
    }
}
