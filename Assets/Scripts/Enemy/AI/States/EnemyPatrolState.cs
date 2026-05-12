using UnityEngine;

public sealed class EnemyPatrolState : IState
{
    private readonly StateMachine _sm;
    private readonly EnemyController _enemy;

    public EnemyPatrolState(StateMachine sm, EnemyController enemy)
    {
        _sm = sm;
        _enemy = enemy;
    }

    public void Enter()
    {
        _enemy.SetCurrentAttack(null);
        _enemy.EnsurePatrolTarget();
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
            _sm.ChangeState<EnemyChaseState>();
            return;
        }

        if (_enemy.IsPatrolPauseActive)
            return;

        if (_enemy.HasReachedPatrolTarget())
            _enemy.SelectNextPatrolTarget();
    }

    public void FixedTick()
    {
        _enemy.ApplyPatrolMovement();
    }
}
