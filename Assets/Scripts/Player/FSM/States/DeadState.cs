using UnityEngine;

public sealed class DeadState : IState
{
    private readonly PlayerContext _ctx;
    private readonly CombatController _combat;

    public DeadState(StateMachine sm, PlayerContext ctx, CombatController combat)
    {
        _ctx = ctx;
        _combat = combat;
    }

    public void Enter()
    {
        _combat?.CancelAction();
        _combat?.SetInvincible(true);
        _combat?.SetHitboxActive(false);

        CombatContext combatCtx = _combat != null ? _combat.Context : null;
        if (combatCtx != null)
        {
            combatCtx.HitstunTimer = 0f;
            combatCtx.KnockbackVelocity = Vector2.zero;
            combatCtx.LastAppliedKnockback = Vector2.zero;
            combatCtx.KnockbackApplyMode = KnockbackApplyMode.Additive;
            combatCtx.ChainWindowOpen = false;
            combatCtx.CancelWindowOpen = false;
            combatCtx.MoveWindowOpen = false;
            combatCtx.BlockWindowOpen = false;
            combatCtx.ParryWindowOpen = false;
            combatCtx.ActionLocked = false;
            combatCtx.ActionEndRequested = false;
            combatCtx.CounterWindowOpen = false;
            combatCtx.CounterWindowTimer = 0f;
            combatCtx.CounterAction = null;
            combatCtx.CounterShortAction = null;
            combatCtx.CounterLongAction = null;
            combatCtx.CounterTransition = null;
            combatCtx.CounterLongHoldThreshold = 0f;
            combatCtx.ActiveGuardSkill = null;
            combatCtx.ActiveGuardFeature = null;
            combatCtx.ActiveSkill = null;
            combatCtx.CurrentNode = null;
            combatCtx.ClearRuntimeTags();
        }

        if (_ctx != null)
        {
            _ctx.Motor?.SetX(0f);
            if (_ctx.FacingComponent != null)
                _ctx.FacingComponent.LockFacing = true;
            _ctx.AnimDriver?.TriggerDeath();
        }
    }

    public void Exit()
    {
        if (_ctx?.FacingComponent != null)
            _ctx.FacingComponent.LockFacing = false;
    }

    public void Tick()
    {

    }

    public void FixedTick()
    {
        if (_ctx?.Motor == null) return;

        float decel = _ctx.Config != null ? _ctx.Config.deceleration : 30f;
        _ctx.Motor.MoveTowardsX(0f, decel, decel);
    }
}
