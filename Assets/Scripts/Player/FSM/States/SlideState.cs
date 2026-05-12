using UnityEngine;

public sealed class SlideState : IState
{
    private readonly StateMachine _sm;
    private readonly PlayerContext _ctx;
    private float _timer;
    private int _dir;

    public SlideState(StateMachine sm, PlayerContext ctx)
    {
        _sm = sm; _ctx = ctx;
    }

    public void Enter()
    {
        _ctx.AnimDriver?.TriggerSlide();
        _timer = _ctx.Config.slideDuration;
        _ctx.TriggerSlideCooldown();
        _dir = _ctx.Facing == 0 ? 1 : _ctx.Facing;
        _ctx.Motor.SetX(_dir * _ctx.ApplyElementalMoveSpeed(_ctx.Stats.SlideSpeed));
        _ctx.FacingComponent.LockFacing = true;
    }

    public void Exit()
    {
        _ctx.FacingComponent.LockFacing = false;
    }

    public void Tick()
    {
        if (!_ctx.Sensors.IsGrounded)
        {
            _sm.ChangeState<AirState>();
            return;
        }

        _timer -= Time.deltaTime;
        if (_timer <= 0f)
        {
            _sm.ChangeState<GroundState>();
        }
    }

    public void FixedTick()
    {
        // 逐渐衰减也行：这里先保持
        _ctx.Motor.SetX(_dir * _ctx.ApplyElementalMoveSpeed(_ctx.Stats.SlideSpeed));
    }
}




