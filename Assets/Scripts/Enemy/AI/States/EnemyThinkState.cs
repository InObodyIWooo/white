public sealed class EnemyThinkState : IState
{
    private readonly StateMachine _sm;
    private readonly EnemyController _enemy;

    public EnemyThinkState(StateMachine sm, EnemyController enemy)
    {
        _sm = sm;
        _enemy = enemy;
    }

    public void Enter()
    {
        _enemy.SetCurrentAttack(null);
        _enemy.StartThinkTimer();
    }

    public void Exit()
    {
    }

    public void Tick()
    {
        if (_enemy.IsDead)
        {
            _sm.ChangeState<EnemyDeadState>();
            return;
        }

        _enemy.TickThinkTimer();
        if (!_enemy.IsThinkFinished)
            return;

        if (_enemy.HasPendingAttack && _enemy.CanExecutePendingAttack())
        {
            _sm.ChangeState<EnemyAttackState>();
            return;
        }

        if (_enemy.HasPendingAttack && !_enemy.CanExecutePendingAttack())
            _enemy.ClearPendingAttack();

        if (!_enemy.Blackboard.HasTarget && _enemy.Blackboard.TimeSinceLastSeen > 0f)
        {
            _enemy.EnterSearchState();
            return;
        }

        _enemy.ReturnToDecisionState();
    }

    public void FixedTick()
    {
        _enemy.StopHorizontal();
    }
}
