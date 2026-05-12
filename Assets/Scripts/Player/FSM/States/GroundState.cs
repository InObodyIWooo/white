using UnityEngine;

public sealed class GroundState : IState
{
    private readonly StateMachine _sm;
    private readonly PlayerContext _ctx;

    public GroundState(StateMachine sm, PlayerContext ctx)
    {
        _sm = sm;
        _ctx = ctx;
    }

    public void Enter()
    {
        _ctx.ExtraJumpsRemaining = Mathf.Max(0, _ctx.Stats.MaxJumpCount - 1);
        _ctx.IsExtraJump = false;
        _ctx.Motor.SetGravityScale(_ctx.Stats.RiseGravityScale);
    }

    public void Exit() { }

    public void Tick()
    {
        if (!_ctx.Sensors.IsGrounded)
        {
            _sm.ChangeState<AirState>();
            return;
        }

        if (_ctx.Input.InteractPressed)
        {
            _ctx.Interactor?.TryInteract();
        }

        // Crouch is disabled. Keep Shift behavior unchanged.
        if (_ctx.Input.DashOrRollPressed && _ctx.RollCooldownTimer <= 0f)
        {
            if (Mathf.Abs(_ctx.Input.Move.x) > 0.2f)
                _sm.ChangeState<RollState>();
            else
                _sm.ChangeState<BackstepState>();
            return;
        }

        if (_ctx.JumpBufferTimer > 0f)
        {
            _ctx.JumpBufferTimer = 0f;
            _ctx.PendingGroundJump = true;
            _sm.ChangeState<AirState>();
            return;
        }
    }

    public void FixedTick()
    {
        float x = _ctx.Input.Move.x;
        float targetSpeed = 0f;

        if (Mathf.Abs(x) > 0.2f)
        {
            float speed = _ctx.Input.RunIntent ? _ctx.Stats.RunSpeed : _ctx.Stats.WalkSpeed;
            speed = _ctx.ApplyElementalMoveSpeed(speed);
            targetSpeed = speed * Mathf.Sign(x);
        }

        _ctx.Motor.MoveTowardsX(targetSpeed, _ctx.Config.acceleration, _ctx.Config.deceleration);
    }
}
