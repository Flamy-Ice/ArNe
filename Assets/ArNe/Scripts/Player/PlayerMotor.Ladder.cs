using UnityEngine;

namespace ArNe.Player
{
    public sealed partial class PlayerMotor
    {
        private enum LadderCrossing { None, ToAxis, ToLanding }

        private const float ClimbThreshold = 0.35f;
        private const float LadderEndPadding = 0.09f;

        private LadderVolume _ladder;
        private LadderCrossing _ladderCrossing;
        private float _climb;
        private float _blockedClimbSign;

        public bool IsClimbingLadder => _ladder != null && _ladder.isActiveAndEnabled;

        private bool TryClimb(ref Vector3 position, float move, double now, float dt)
        {
            if (!Has(MovementAbilities.Ladder) || IsDashing || IsSliding || IsTraversingLedge)
                return false;

            var direction = Mathf.Abs(_climb) >= ClimbThreshold ? Mathf.Sign(_climb) : 0f;
            if (!IsClimbingLadder)
            {
                if (direction == 0f || direction == _blockedClimbSign || HasQueuedJump(now) || (_dashPressed && CanDash))
                    return false;

                var ladder = _queries.FindLadder(position, LadderEndPadding, descending: direction < 0f);
                if (ladder == null || (IsCrouched && !_queries.CanStand(position, _standingHeight)))
                    return false;

                _ladder = ladder;
                _ladderCrossing = direction < 0f && ladder.IsAtLanding(position, _capsule.radius, _collisionSkin, LadderEndPadding)
                    ? LadderCrossing.ToAxis : LadderCrossing.None;
                IsCrouched = false;
                SetCapsuleHeight(_standingHeight);
                _lastGroundedAt = double.NegativeInfinity;
                _mustLeaveGround = false;
                ActiveJump = JumpKind.None;
                _jumpRising = false;
                _airCarry = 0f;
                IsSprinting = false;
                IsWallSliding = false;
                _wallSide = 0f;
                _wallKickRemaining = 0f;
            }
            else if (HasQueuedJump(now) && !_queries.Overlaps(position, _ladder.ThroughPlatform))
            {
                ExitLadder(direction);
                _jumpPressedAt = double.NegativeInfinity;
                if (Has(MovementAbilities.Jump))
                {
                    _velocity = new Vector2(move * _tuning.WalkSpeed, _jumpSpeed);
                    MarkJumpLaunched(JumpKind.Ladder);
                }
                return false;
            }
            else if (direction == 0f && Mathf.Abs(move) >= ClimbThreshold
                && !_queries.Overlaps(position, _ladder.ThroughPlatform))
            {
                ExitLadder(direction);
                return false;
            }

            var bounds = _ladder.Bounds;
            var landingClearance = 2f * _collisionSkin;
            var top = bounds.max.y + landingClearance;
            var bottom = bounds.min.y;
            var targetX = bounds.center.x;
            if (_ladderCrossing == LadderCrossing.ToLanding && !_ladder.TryGetLanding(_collisionSkin, out targetX))
            {
                ExitLadder(direction);
                return false;
            }

            var x = Mathf.MoveTowards(position.x, targetX, _tuning.LadderSpeed * dt);
            var y = _ladderCrossing != LadderCrossing.None ? top
                : Mathf.Clamp(position.y + (direction == 0f ? 0f : _climb * _tuning.LadderSpeed * dt), bottom, top);
            var motion = new Vector2(x - position.x, y - position.y);
            _velocity = motion / dt;
            _queries.Move(ref position, motion, ref _velocity, false, out _, ignoredSupport: _ladder.ThroughPlatform);

            if (_ladderCrossing != LadderCrossing.None)
            {
                if (Mathf.Abs(position.x - targetX) <= 0.001f)
                {
                    if (_ladderCrossing == LadderCrossing.ToLanding)
                        ExitLadder(1f);
                    else
                        _ladderCrossing = LadderCrossing.None;
                }
            }
            else if (direction > 0f && position.y >= top - 0.001f)
            {
                if (_ladder.TryGetLanding(_collisionSkin, out _))
                    _ladderCrossing = LadderCrossing.ToLanding;
                else
                    ExitLadder(direction);
            }
            else if (direction < 0f && position.y <= bottom + landingClearance)
            {
                ExitLadder(direction);
            }
            return true;
        }

        private void ExitLadder(float direction)
        {
            _ladder = null;
            _ladderCrossing = LadderCrossing.None;
            _blockedClimbSign = direction;
            _velocity = Vector2.zero;
        }

        private void ClearLadder()
        {
            _ladder = null;
            _ladderCrossing = LadderCrossing.None;
            _climb = 0f;
            _blockedClimbSign = 0f;
        }
    }
}
