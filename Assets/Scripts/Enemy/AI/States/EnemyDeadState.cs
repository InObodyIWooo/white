using UnityEngine;

public sealed class EnemyDeadState : IState
{
    private readonly EnemyController _enemy;

    public EnemyDeadState(StateMachine sm, EnemyController enemy)
    {
        _enemy = enemy;
    }

    public void Enter()
    {
        _enemy.SetCurrentAttack(null);
        _enemy.AnimDriver?.TriggerDeath();
    }

    public void Exit()
    {
    }

    public void Tick()
    {
    }

    public void FixedTick()
    {
        if (_enemy.Motor == null)
            return;

        EnemyBrainSO brain = _enemy.Brain;
        float decel = brain != null ? brain.hitstunDeceleration : 40f;
        _enemy.Motor.MoveTowardsX(0f, decel, decel);
        _enemy.Motor.SetHorizontal(0f);
    }
}
