using UnityEngine;

public sealed class WallSlideState : IState
{
    private readonly StateMachine _sm;
    private readonly PlayerContext _ctx;
    private int _wallSide; // -1 left, +1 right

    public WallSlideState(StateMachine sm, PlayerContext ctx)
    {
        _sm = sm; _ctx = ctx;
    }

    public void Enter()
    {
        _ctx.AnimDriver?.TriggerWallSlide();
        _wallSide = ResolveWallSide();
        if (_wallSide == 0)
            _wallSide = _ctx.Facing != 0 ? _ctx.Facing : 1;

        if (_wallSide != 0)
        {
            _ctx.FacingComponent.SetFacing(_wallSide);
            _ctx.Facing = _ctx.FacingComponent.Facing;
        }

        _ctx.WallStickTimer = _ctx.Config.wallStickTime;

        _ctx.FacingComponent.LockFacing = true;
        _ctx.FacingComponent.SetSpriteFlipExtra(true);
    }

    public void Exit()
    {
        _ctx.FacingComponent.SetSpriteFlipExtra(false);
        _ctx.FacingComponent.LockFacing = false;
    }

    public void Tick()
    {
        if (_ctx.Sensors.IsGrounded)
        {
            _ctx.AnimDriver?.TriggerLand();
            _sm.ChangeState<GroundState>();
            return;
        }

        bool touchingWall = _ctx.Sensors.IsTouchingWall;
        if (!touchingWall)
        {
            StartWallCoyote();
            _sm.ChangeState<AirState>();
            return;
        }

        // Jump has priority while on wall.
        if (_ctx.JumpBufferTimer > 0f)
        {
            float inputX = _ctx.Input.Move.x;
            int inputDir = Mathf.Abs(inputX) > 0.2f ? (inputX > 0f ? 1 : -1) : 0;
            int awayDir = _wallSide != 0 ? -_wallSide : (_ctx.Facing >= 0 ? 1 : -1);
            int jumpDir = (inputDir != 0 && inputDir != _wallSide) ? inputDir : awayDir;
            _ctx.DoJump(consumeExtraJump: false);
            _ctx.Motor.SetX(jumpDir * _ctx.Config.wallJumpHorizontalSpeed);
            _ctx.ForceAirSpeedCap = true;
            _ctx.WallDetachTimer = _ctx.Config.wallDetachTime;
            _sm.ChangeState<AirState>();
            return;
        }

        // Allow ledge grab during wall slide (requires X input).
        if (_ctx.WallDetachTimer <= 0f && _ctx.Sensors.IsLedge)
        {
            float inputX = _ctx.Input.Move.x;
            int inputDir = Mathf.Abs(inputX) > 0.2f ? (inputX > 0f ? 1 : -1) : 0;
            if (inputDir != 0)
            {
                int side = _ctx.Facing >= 0 ? 1 : -1;
                if (inputDir == side)
                {
                    Vector2 ledgePoint = _ctx.Sensors.LedgePoint;
                    Vector2 offset = new Vector2(_ctx.Config.ledgeGrabOffset.x * -side, _ctx.Config.ledgeGrabOffset.y);
                    _ctx.LedgeSide = side;
                    _ctx.LedgePoint = ledgePoint;
                    _ctx.LedgeSnapPoint = ledgePoint + offset;
                    _sm.ChangeState<LedgeGrabState>();
                    return;
                }
            }
        }

        float inputXWall = _ctx.Input.Move.x;
        float absInputX = Mathf.Abs(inputXWall);

        int wallSide = _wallSide != 0 ? _wallSide : (_ctx.Facing != 0 ? _ctx.Facing : 1);
        bool towardWall = absInputX > 0.2f && Mathf.Sign(inputXWall) == wallSide;

        if (towardWall)
        {
            _ctx.WallStickTimer = _ctx.Config.wallStickTime;
        }
        else if (_ctx.WallStickTimer <= 0f)
        {
            _ctx.WallDetachTimer = _ctx.Config.wallDetachTime;
            StartWallCoyote();
            _sm.ChangeState<AirState>();
            return;
        }

        if (_ctx.Input.DashOrRollPressed && _ctx.DashCooldownTimer <= 0f && _ctx.CanUseAirDash())
        {
            _sm.ChangeState<DashState>();
            return;
        }
    }

    public void FixedTick()
    {
        var v = _ctx.Motor.Velocity;
        if (v.y < -_ctx.Config.wallSlideSpeed)
            v.y = -_ctx.Config.wallSlideSpeed;
        v.x = 0f;
        _ctx.Motor.Velocity = v;
    }

    private int ResolveWallSide()
    {
        if (!_ctx.Sensors.IsTouchingWall)
            return 0;

        if (_ctx.Facing != 0) return _ctx.Facing;
        return 1;
    }

    private void StartWallCoyote()
    {
        _ctx.WallCoyoteTimer = _ctx.Config.wallCoyoteTime;
    }
}
