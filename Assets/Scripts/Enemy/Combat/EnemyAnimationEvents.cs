using UnityEngine;

public sealed class EnemyAnimationEvents : MonoBehaviour
{
    [SerializeField] private EnemyController enemy;
    [SerializeField] private LocomotionFxEmitter locomotionFx;

    private void Awake()
    {
        if (enemy == null)
            enemy = GetComponentInParent<EnemyController>();
        if (locomotionFx == null)
            locomotionFx = GetComponentInParent<LocomotionFxEmitter>(true);
    }

    public void AE_AttackExecute()
    {
        enemy?.NotifyAttackExecuteFromAnimation();
    }

    public void AE_AttackEnd()
    {
        enemy?.NotifyAttackFinishFromAnimation();
    }

    public void AE_OpenHitbox()
    {
        enemy?.NotifyAttackHitboxOpenFromAnimation();
    }

    public void AE_CloseHitbox()
    {
        enemy?.NotifyAttackHitboxCloseFromAnimation();
    }

    public void AE_ResetHitbox()
    {
        enemy?.NotifyAttackHitboxResetFromAnimation();
    }

    public void AE_LockFacing()
    {
        enemy?.NotifyFacingLockFromAnimation(true);
    }

    public void AE_UnlockFacing()
    {
        enemy?.NotifyFacingLockFromAnimation(false);
    }

    public void AE_FxPlay(int fxId)
    {
        locomotionFx?.Play((LocomotionFxId)fxId);
    }

    public void AE_RunStepL()
    {
        locomotionFx?.PlayRunStepLeft();
    }

    public void AE_RunStepR()
    {
        locomotionFx?.PlayRunStepRight();
    }
}
