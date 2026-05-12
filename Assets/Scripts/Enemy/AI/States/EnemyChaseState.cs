public sealed class EnemyChaseState : IState
{
    private readonly StateMachine _sm;
    private readonly EnemyController _enemy;

    public EnemyChaseState(StateMachine sm, EnemyController enemy)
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

        if (!_enemy.Blackboard.HasTarget)
        {
            _enemy.ClearPendingAttack();
            _enemy.EnterSearchState();
            return;
        }

        if (_enemy.HasPendingAttack)
            _enemy.ClearPendingAttack();

        if (_enemy.ShouldEnterCombat())
            _sm.ChangeState<EnemyCombatState>();
    }

    public void FixedTick()
    {
        _enemy.ApplyChaseMovement();
    }
}
