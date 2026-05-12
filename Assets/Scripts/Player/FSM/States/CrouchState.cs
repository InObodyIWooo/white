
using UnityEngine;

public sealed class CrouchState : IState
{
    private readonly StateMachine _sm;
    private readonly PlayerContext _ctx;

    public CrouchState(StateMachine sm, PlayerContext ctx)
    {
        _sm = sm; _ctx = ctx;
    }

    public void Enter()
    {
        _ctx.AnimDriver?.TriggerCrouch();
        _ctx.Motor.SetX(0f);
        _ctx.ColliderController?.SetLowProfile();
    }

    public void Exit()
    {
        if (_ctx.ColliderController != null && _ctx.Sensors.CanStand())
            _ctx.ColliderController.SetStandProfile();
    }

    public void Tick()
    {
        if (!_ctx.Input.DownHeld && _ctx.Sensors.CanStand())
        {
            _sm.ChangeState<GroundState>();
            return;
        }

        // 下蹲时也允许翻滚（看你设计）
        if (_ctx.Input.DashOrRollPressed && _ctx.RollCooldownTimer <= 0f)
        {
            _sm.ChangeState<RollState>();
            return;
        }
    }

    public void FixedTick()
    {
        _ctx.Motor.SetX(0f);
    }
}
