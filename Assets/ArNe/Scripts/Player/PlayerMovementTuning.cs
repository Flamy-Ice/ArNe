using UnityEngine;

namespace ArNe.Player
{
    [CreateAssetMenu(menuName = "ArNe/Player/Movement Tuning", fileName = "SO_Player_Movement")]
    public sealed class PlayerMovementTuning : ScriptableObject
    {
        [field: Header("Speed (m/s)")]
        [field: SerializeField, Min(0f)] public float WalkSpeed { get; private set; } = 6.2f;
        [field: SerializeField, Min(0f)] public float SprintSpeed { get; private set; } = 9.4f;
        [field: SerializeField, Min(0f)] public float CrouchSpeed { get; private set; } = 2.7f;
        [field: SerializeField, Min(0f)] public float MaximumFallSpeed { get; private set; } = 21f;

        [field: Header("Acceleration (m/s²)")]
        [field: SerializeField, Min(0f)] public float Acceleration { get; private set; } = 56f;
        [field: SerializeField, Min(0f)] public float Braking { get; private set; } = 76f;
        [field: SerializeField, Min(0f)] public float Reversal { get; private set; } = 100f;
        [field: SerializeField, Range(0f, 1f)] public float AirControl { get; private set; } = 0.65f;

        [field: Header("Jump (metres and seconds)")]
        [field: SerializeField, Min(0.1f)] public float JumpHeight { get; private set; } = 2.15f;
        [field: SerializeField, Min(0.05f)] public float RiseTime { get; private set; } = 0.35f;
        [field: SerializeField, Range(0.1f, 1f)] public float ReleaseSpeedFraction { get; private set; } = 0.45f;
        [field: SerializeField, Min(0f)] public float CoyoteTime { get; private set; } = 0.10f;
        [field: SerializeField, Min(0f)] public float JumpBuffer { get; private set; } = 0.12f;
        [field: SerializeField, Min(0f)] public float ApexSpeedThreshold { get; private set; } = 1.65f;
        [field: SerializeField, Range(0.15f, 1f)] public float ApexGravityFraction { get; private set; } = 0.5f;
        [field: SerializeField, Min(1f)] public float FallGravityMultiplier { get; private set; } = 1.23f;

        [field: Header("Dash (m/s and seconds)")]
        [field: SerializeField, Min(0.1f)] public float DashSpeed { get; private set; } = 18f;
        [field: SerializeField, Min(0.02f)] public float DashDuration { get; private set; } = 0.14f;
        [field: SerializeField, Min(0f)] public float DashCooldown { get; private set; } = 0.28f;

        [field: Header("Capsule (metres and degrees)")]
        [field: SerializeField, Min(0.2f)] public float CrouchHeight { get; private set; } = 0.86f;
        [field: SerializeField, Min(0.001f)] public float Skin { get; private set; } = 0.018f;
        [field: SerializeField, Min(0.01f)] public float GroundSnap { get; private set; } = 0.11f;
        [field: SerializeField, Range(0f, 70f)] public float MaximumSlope { get; private set; } = 47f;

        [field: Header("Transitions")]
        [field: SerializeField, Min(0f)] public float RunJumpCarry { get; private set; } = 0.38f;
        [field: SerializeField, Min(0f)] public float CarryDecay { get; private set; } = 5f;
        [field: SerializeField, Min(0f)] public float LandingAssistDistance { get; private set; } = 0.45f;
        [field: SerializeField, Min(1f)] public float LandingControlMultiplier { get; private set; } = 1.75f;
        [field: SerializeField, Min(0f)] public float DashJumpBuffer { get; private set; } = 0.17f;
        [field: SerializeField, Min(0f)] public float DashRecoveryTime { get; private set; } = 0.16f;
        [field: SerializeField, Min(0f)] public float DashCoastBrake { get; private set; } = 48f;
        [field: SerializeField, Min(0f)] public float DashReleaseBrake { get; private set; } = 175f;
        [field: SerializeField, Min(0f)] public float UpwardDashSpeed { get; private set; } = 16f;

        [field: Header("Slide")]
        [field: SerializeField, Min(0f)] public float SlideMinimumEntrySpeed { get; private set; } = 6.7f;
        [field: SerializeField, Min(0.02f)] public float SlideDuration { get; private set; } = 0.46f;
        [field: SerializeField, Min(0f)] public float SlideBrake { get; private set; } = 13f;
        [field: SerializeField, Range(1f, 47f)] public float DownhillSlideMinimumAngle { get; private set; } = 8f;

        [field: Header("Ladder")]
        [field: SerializeField, Min(0.1f)] public float LadderSpeed { get; private set; } = 4f;

        [field: Header("Terrain")]
        [field: SerializeField, Min(0f)] public float VaultHeight { get; private set; } = 0.42f;
        [field: SerializeField, Min(0f)] public float MantleHeight { get; private set; } = 1.25f;
        [field: SerializeField, Min(0.1f)] public float TraversalSpeed { get; private set; } = 8f;
        [field: SerializeField, Min(0f)] public float CornerCorrection { get; private set; } = 0.12f;
        [field: SerializeField, Min(0f)] public float WallSlideSpeed { get; private set; } = 3.2f;
        [field: SerializeField, Min(0f)] public float WallJumpSpeedX { get; private set; } = 7.6f;
        [field: SerializeField, Min(0f)] public float WallJumpSpeedY { get; private set; } = 10.1f;
        [field: SerializeField, Min(0f)] public float WallJumpSteerDelay { get; private set; } = 0.12f;
        [field: SerializeField, Min(1f)] public float FastFallGravityMultiplier { get; private set; } = 2.1f;
        [field: SerializeField, Min(0f)] public float FastFallMaximumSpeed { get; private set; } = 29f;
        [field: SerializeField, Range(0f, 1f)] public float PlatformMomentum { get; private set; } = 0.75f;
    }
}
