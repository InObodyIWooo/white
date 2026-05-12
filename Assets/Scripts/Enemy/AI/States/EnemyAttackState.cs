using UnityEngine;

public sealed class EnemyAttackState : IState
{
    private readonly StateMachine _sm;
    private readonly EnemyController _enemy;

    private EnemyAttackSO _attack;
    private bool _executed;

    public EnemyAttackState(StateMachine sm, EnemyController enemy)
    {
        _sm = sm;
        _enemy = enemy;
    }

    public void Enter()
    {
        if (!_enemy.TryConsumePendingAttack(out _attack))
        {
            _attack = null;
            _enemy.ReturnToDecisionState();
            return;
        }

        _enemy.SetCurrentAttack(_attack);
        _enemy.MarkAttackUsed(_attack);
        _enemy.SetFacingLocked(false);
        _enemy.FaceTarget();
        _enemy.AnimDriver?.TriggerAttack(_attack.animationId);
        _executed = false;
    }

    public void Exit()
    {
        if (_attack != null && _attack.mode == EnemyAttackMode.MeleeHitbox)
            _enemy.AttackExecutor?.CloseMeleeHitbox(_attack.meleeHitboxId);

        _enemy.SetFacingLocked(false);
        _enemy.SetCurrentAttack(null);
        _attack = null;
    }

    public void Tick()
    {
        if (_enemy.IsDead)
        {
            _sm.ChangeState<EnemyDeadState>();
            return;
        }

        if (_attack == null)
        {
            _enemy.ReturnToDecisionState();
            return;
        }

        if (_attack.faceTargetDuringAttack)
            _enemy.FaceTarget();
    }

    public void FixedTick()
    {
        if (_attack == null)
        {
            _enemy.StopHorizontal();
            return;
        }

        if (_attack.lockMovement)
        {
            _enemy.StopHorizontal();
            return;
        }

        if (!_executed && Mathf.Abs(_attack.moveSpeedDuringWindup) > 0.0001f && _enemy.Motor != null)
        {
            float moveSpeed = _enemy.ApplyElementalMoveSpeed(_attack.moveSpeedDuringWindup) * _enemy.FacingSign;
            EnemyBrainSO brain = _enemy.Brain;
            float accel = brain != null ? brain.chaseAcceleration : 20f;
            float decel = brain != null ? brain.chaseDeceleration : 25f;
            _enemy.Motor.MoveTowardsX(moveSpeed, accel, decel);
            return;
        }

        _enemy.StopHorizontal();
    }

    private void ExecuteAttack()
    {
        if (_attack == null || _executed)
            return;

        bool manualMeleeWindow = _attack.mode == EnemyAttackMode.MeleeHitbox && _attack.meleeWindowByAnimationEvents;
        if (!manualMeleeWindow)
            _enemy.ExecuteAttack(_attack);

        _executed = true;
    }

    public void OnAnimationExecuteEvent()
    {
        if (_attack == null || _executed)
            return;

        ExecuteAttack();
    }

    public void OnAnimationFinishEvent()
    {
        if (_attack == null)
            return;

        if (!_executed)
            ExecuteAttack();

        _enemy.EnterThinkState();
    }

    public void OnAnimationOpenHitboxEvent()
    {
        if (_attack == null || _attack.mode != EnemyAttackMode.MeleeHitbox || !_attack.meleeWindowByAnimationEvents)
            return;

        _enemy.AttackExecutor?.OpenMeleeHitbox(_attack, _enemy, _enemy.Blackboard, 0f);
    }

    public void OnAnimationCloseHitboxEvent()
    {
        if (_attack == null || _attack.mode != EnemyAttackMode.MeleeHitbox || !_attack.meleeWindowByAnimationEvents)
            return;

        _enemy.AttackExecutor?.CloseMeleeHitbox(_attack.meleeHitboxId);
    }
}
