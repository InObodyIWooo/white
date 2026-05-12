public sealed class EnemySearchState : IState
{
    private readonly StateMachine _sm;
    private readonly EnemyController _enemy;

    public EnemySearchState(StateMachine sm, EnemyController enemy)
    {
        _sm = sm;
        _enemy = enemy;
    }

    public void Enter()
    {
        _enemy.SetCurrentAttack(null);
        _enemy.ClearPendingAttack();
        _enemy.StartSearchTimer();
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

        if (_enemy.Blackboard.HasTarget)
        {
            _enemy.EnterThinkState();
            return;
        }

        _enemy.TickSearchTimer();
        if (!_enemy.IsSearchFinished)
            return;

        _enemy.ReturnToDecisionState();
    }

    public void FixedTick()
    {
        _enemy.ApplySearchMovement();
    }
}
