public sealed class EnemyIdleState : IState
{
    private readonly StateMachine _sm;
    private readonly EnemyController _enemy;

    public EnemyIdleState(StateMachine sm, EnemyController enemy)
    {
        _sm = sm;
        _enemy = enemy;
    }

    public void Enter()
    {
        _enemy.SetCurrentAttack(null);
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

        if (!_enemy.Blackboard.HasTarget && _enemy.SupportsPatrol)
        {
            _sm.ChangeState<EnemyPatrolState>();
            return;
        }

        if (_enemy.Blackboard.HasTarget)
        {
            _sm.ChangeState<EnemyChaseState>();
            return;
        }
    }

    public void FixedTick()
    {
        _enemy.StopHorizontal();
    }
}
