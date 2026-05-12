using UnityEngine;

public sealed class EnemyCombatState : IState
{
    private readonly StateMachine _sm;
    private readonly EnemyController _enemy;
    private float _decisionTimer;

    public EnemyCombatState(StateMachine sm, EnemyController enemy)
    {
        _sm = sm;
        _enemy = enemy;
    }

    public void Enter()
    {
        _enemy.SetCurrentAttack(null);
        _decisionTimer = 0f;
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

        if (!_enemy.ShouldStayInCombat())
        {
            _sm.ChangeState<EnemyChaseState>();
            return;
        }

        _decisionTimer -= Time.deltaTime;
        if (_decisionTimer > 0f)
            return;

        _decisionTimer = _enemy.GetCombatDecisionInterval();
        if (_enemy.TrySelectAttack(out EnemyAttackSO attack))
        {
            _enemy.SetPendingAttack(attack);
            _enemy.EnterThinkState();
        }
    }

    public void FixedTick()
    {
        _enemy.ApplyCombatMovement();
    }
}
