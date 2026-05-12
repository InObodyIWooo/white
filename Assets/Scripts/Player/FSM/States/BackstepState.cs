using UnityEngine;

public sealed class BackstepState : IState
{
    private readonly StateMachine _sm;
    private readonly PlayerContext _ctx;
    private float _timer;
    private float _dir;
    private bool _backstepYApplied;

    public BackstepState(StateMachine sm, PlayerContext ctx)
    {
        _sm = sm;
        _ctx = ctx;
    }

    public void Enter()
    {
        _dir = -_ctx.Facing;
        if (Mathf.Abs(_dir) < 0.001f)
            _dir = 1f;

        _ctx.AnimDriver?.SetRollBackstep(true);
        _ctx.AnimDriver?.TriggerRoll();
        _timer = _ctx.Config.rollDuration;
        _ctx.TriggerRollCooldown();
        _ctx.FacingComponent.LockFacing = true;
        _ctx.Combat?.SetInvincible(true);
        _ctx.AfterimageEmitter?.SetEmitting(true);
        _ctx.LocomotionFx?.PlayBackstepStart();
        _ctx.LocomotionAudio?.PlayBackstepStart();
        _backstepYApplied = false;
        ApplyBackstepVelocity();
    }

    public void Exit()
    {
        _ctx.Combat?.SetInvincible(false);
        _ctx.AfterimageEmitter?.SetEmitting(false);
        _ctx.LocomotionFx?.PlayBackstepEnd();
        _ctx.LocomotionAudio?.PlayBackstepEnd();
        _ctx.FacingComponent.LockFacing = false;
        _ctx.AnimDriver?.SetRollBackstep(false);
    }

    public void Tick()
    {
        _timer -= Time.deltaTime;
        if (_timer > 0f) return;

        if (!_ctx.Sensors.IsGrounded)
        {
            _sm.ChangeState<AirState>();
            return;
        }

        _sm.ChangeState<GroundState>();
    }

    public void FixedTick()
    {
        ApplyBackstepVelocity();
    }

    private void ApplyBackstepVelocity()
    {
        Vector2 v = _ctx.Stats.BackstepVelocity;
        float sign = Mathf.Abs(_dir) > 0.0001f ? Mathf.Sign(_dir) : 1f;
        v.x = _ctx.ApplyElementalMoveSpeed(Mathf.Abs(v.x)) * sign;
        if (!_backstepYApplied)
        {
            _ctx.Motor.Velocity = v;
            _backstepYApplied = true;
        }
        else
        {
            _ctx.Motor.SetX(v.x);
        }
    }
}
