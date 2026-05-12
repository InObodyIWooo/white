public sealed class EnemyHitstunState : IState
{
    private readonly StateMachine _sm;
    private readonly EnemyController _enemy;

    public EnemyHitstunState(StateMachine sm, EnemyController enemy)
    {
        _sm = sm;
        _enemy = enemy;
    }

    public void Enter()
    {
        _enemy.SetCurrentAttack(null);
        _enemy.AnimDriver?.TriggerHit();
        _enemy.PlayHitstunFx();
    }

    public void Exit()
    {
        _enemy.ClearHitstunMovementLock();
    }

    public void Tick()
    {
        if (_enemy.IsDead)
        {
            _sm.ChangeState<EnemyDeadState>();
            return;
        }

        _enemy.TickHitstunTimer();
        if (_enemy.Blackboard.HitstunTimer > 0f)
            return;

        _enemy.EnterThinkState();
    }

    public void FixedTick()
    {
        if (_enemy.HitstunLocksMovement)
            _enemy.StopHorizontalForHitstun();
    }
}
