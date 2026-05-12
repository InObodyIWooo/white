using UnityEngine;

public sealed class HitstunState : IState
{
    private readonly StateMachine _sm;
    private readonly PlayerContext _ctx;
    private readonly CombatController _combat;

    public HitstunState(StateMachine sm, PlayerContext ctx, CombatController combat)
    {
        _sm = sm;
        _ctx = ctx;
        _combat = combat;
    }

    public void Enter()
    {
        _combat?.CancelAction();
        _ctx.AnimDriver?.TriggerHit();
        _ctx.HitEffects?.PlayHitstunFx();
    }

    public void Exit()
    {
    }

    public void Tick()
    {
        var combatCtx = _combat?.Context;
        if (combatCtx == null)
        {
            ReturnToLocomotion();
            return;
        }

        combatCtx.HitstunTimer = Mathf.Max(0f, combatCtx.HitstunTimer - Time.deltaTime);
        if (combatCtx.HitstunTimer > 0f) return;

        ReturnToLocomotion();
    }

    public void FixedTick()
    {
        if (_ctx?.Motor == null) return;

        float decel = _ctx.Config != null ? _ctx.Config.deceleration : 30f;
        _ctx.Motor.MoveTowardsX(0f, decel, decel);
    }

    private void ReturnToLocomotion()
    {
        if (_ctx.Sensors.IsGrounded)
            _sm.ChangeState<GroundState>();
        else
            _sm.ChangeState<AirState>();
    }
}
