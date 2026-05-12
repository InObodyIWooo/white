using UnityEngine;

public sealed class DashState : IState
{
    private readonly StateMachine _sm;
    private readonly PlayerContext _ctx;

    private float _timer;
    private float _prevGravity;
    private int _dir;
    
    public DashState(StateMachine sm, PlayerContext ctx)
    {
        _sm = sm; _ctx = ctx;
    }

    public void Enter()
    {
        if (!_ctx.CanUseAirDash())
        {
            _sm.ChangeState<AirState>();
            return;
        }

        _ctx.AnimDriver?.TriggerDash();
        _dir = _ctx.Facing;
        _timer = _ctx.Config.dashDuration;
        _ctx.TriggerDashCooldown();

        _prevGravity = _ctx.Motor.Rigidbody.gravityScale;
        _ctx.Motor.SetGravityScale(0f);

        _ctx.Motor.Velocity = new Vector2(_dir * _ctx.ApplyElementalMoveSpeed(_ctx.Stats.DashSpeed), 0f);

        _ctx.FacingComponent.LockFacing = true;
        _ctx.Combat?.SetInvincible(true);
        _ctx.AfterimageEmitter?.SetEmitting(true);
        _ctx.LocomotionFx?.PlayDashStart();
        _ctx.LocomotionAudio?.PlayDashStart();
    }

    public void Exit()
    {
        _ctx.Combat?.SetInvincible(false);
        _ctx.AfterimageEmitter?.SetEmitting(false);
        _ctx.LocomotionFx?.PlayDashEnd();
        _ctx.LocomotionAudio?.PlayDashEnd();
        _ctx.Motor.SetGravityScale(_prevGravity);
        _ctx.FacingComponent.LockFacing = false;
        _ctx.ForceAirSpeedCap = true;
    }

    public void Tick()
    {
        _timer -= Time.deltaTime;
        if (_timer <= 0f)
        {
            _sm.ChangeState<AirState>();
        }
    }

    public void FixedTick()
    {
        // 保持冲刺速度（不被空中控制打断）
        _ctx.Motor.SetX(_dir * _ctx.ApplyElementalMoveSpeed(_ctx.Stats.DashSpeed));
        _ctx.Motor.SetY(0f);
    }
}
