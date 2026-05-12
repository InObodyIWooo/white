using UnityEngine;

public sealed class LedgeGrabState : IState
{
    private readonly StateMachine _sm;
    private readonly PlayerContext _ctx;
    private Vector2 _snapPoint;
    private int _side;
    private bool _climbing;

    public LedgeGrabState(StateMachine sm, PlayerContext ctx)
    {
        _sm = sm; _ctx = ctx;
    }

    public void Enter()
    {
        _ctx.IsLedgeGrabbing = true;
        _ctx.AnimDriver?.TriggerLedgeGrab();
        _climbing = false;
        _side = _ctx.LedgeSide != 0 ? _ctx.LedgeSide : (_ctx.Facing != 0 ? _ctx.Facing : 1);
        _snapPoint = _ctx.LedgeSnapPoint;
        if (_snapPoint == Vector2.zero)
        {
            Vector2 offset = new Vector2(_ctx.Config.ledgeGrabOffset.x * -_side, _ctx.Config.ledgeGrabOffset.y);
            _snapPoint = _ctx.LedgePoint + offset;
        }

        if (_side != 0)
        {
            _ctx.FacingComponent.SetFacing(_side);
            _ctx.Facing = _ctx.FacingComponent.Facing;
        }

        _ctx.FacingComponent.LockFacing = true;
        _ctx.Motor.Velocity = Vector2.zero;
        _ctx.Motor.Rigidbody.position = _snapPoint;
        _ctx.Motor.SetGravityScale(0f);
    }

    public void Exit()
    {
        _ctx.IsLedgeGrabbing = false;
        _ctx.FacingComponent.LockFacing = false;
        _ctx.Motor.SetGravityScale(_ctx.Stats.FallGravityScale);
    }

    public void Tick()
    {
        if (!_climbing && _ctx.Input.UpHeld)
        {
            _climbing = true;
            _ctx.LedgeClimbFinished = false;
            _ctx.AnimDriver?.TriggerLedgeClimb();
        }

        if (_climbing && _ctx.LedgeClimbFinished)
        {
            Debug.Log("LedgeClimbFinished");
            _sm.ChangeState<GroundState>();
            return;
        }

        if (!_climbing && _ctx.Input.JumpPressed)
        {
            int jumpDir = _side != 0 ? -_side : -_ctx.Facing;
            _ctx.DoJump(consumeExtraJump: false);
            _ctx.Motor.SetX(jumpDir * _ctx.Config.wallJumpHorizontalSpeed);
            _ctx.WallDetachTimer = _ctx.Config.wallDetachTime;
            _sm.ChangeState<AirState>();
            return;
        }
    }

    public void FixedTick()
    {
        if (_climbing)
            return;
        _ctx.Motor.Velocity = Vector2.zero;
        _ctx.Motor.Rigidbody.position = _snapPoint;
    }
}
