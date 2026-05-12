using UnityEngine;

public sealed class RollState : IState
{
    private readonly StateMachine _sm;
    private readonly PlayerContext _ctx;
    private float _timer;
    private float _dir;

    public RollState(StateMachine sm, PlayerContext ctx)
    {
        _sm = sm; _ctx = ctx;
    }

    public void Enter()
    {
        float inputX = _ctx.Input.Move.x;
        _dir = Mathf.Abs(inputX) > 0.2f ? Mathf.Sign(inputX) : _ctx.Facing;
        if (Mathf.Abs(_dir) < 0.001f)
            _dir = 1f;

        _ctx.FacingComponent.SetFacing((int)Mathf.Sign(_dir));
        _ctx.Facing = _ctx.FacingComponent.Facing;
        _ctx.AnimDriver?.SetRollBackstep(false);
        _ctx.AnimDriver?.TriggerRoll();
        _timer = _ctx.Config.rollDuration;
        _ctx.TriggerRollCooldown();
        _ctx.FacingComponent.LockFacing = true;
        _ctx.ColliderController?.SetLowProfile();
        _ctx.Combat?.SetInvincible(true);
        _ctx.AfterimageEmitter?.SetEmitting(true);
        _ctx.LocomotionFx?.PlayRollStart();
        _ctx.LocomotionAudio?.PlayRollStart();
        ApplyRollVelocity();
    }

    public void Exit()
    {
        _ctx.Combat?.SetInvincible(false);
        _ctx.AfterimageEmitter?.SetEmitting(false);
        _ctx.LocomotionFx?.PlayRollEnd();
        _ctx.LocomotionAudio?.PlayRollEnd();
        _ctx.FacingComponent.LockFacing = false;
        _ctx.AnimDriver?.SetRollBackstep(false);
        if (_ctx.ColliderController != null && _ctx.Sensors.CanStand())
            _ctx.ColliderController.SetStandProfile();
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

        if (!_ctx.Sensors.CanStand())
            return;

        _sm.ChangeState<GroundState>();
    }

    public void FixedTick()
    {
        ApplyRollVelocity();
    }

    private void ApplyRollVelocity()
    {
        _ctx.Motor.SetX(_dir * _ctx.ApplyElementalMoveSpeed(_ctx.Stats.RollSpeed));
    }
}
