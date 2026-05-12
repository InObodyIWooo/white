using UnityEngine;

public sealed class CombatAnimationEvents : MonoBehaviour
{
    [SerializeField] private CombatController combat;

    private void Awake()
    {
        if (combat == null)
            combat = GetComponentInParent<CombatController>();
    }

    public void AE_OpenHitbox()
    {
        combat?.SetHitboxActive(true);
    }

    public void AE_CloseHitbox()
    {
        combat?.SetHitboxActive(false);
    }

    public void AE_ResetHitbox()
    {
        combat?.ResetHitboxHitCache();
    }

    public void AE_OpenChainWindow()
    {
        combat?.SetChainWindowOpen(true);
    }

    public void AE_CloseChainWindow()
    {
        combat?.SetChainWindowOpen(false);
    }

    public void AE_OpenCancelWindow()
    {
        combat?.SetCancelWindowOpen(true);
    }

    public void AE_CloseCancelWindow()
    {
        combat?.SetCancelWindowOpen(false);
    }

    public void AE_MoveStart()
    {
        combat?.SetMoveWindowOpen(true);
    }

    public void AE_MoveStop()
    {
        combat?.SetMoveWindowOpen(false);
    }

    public void AE_SetPhase(int phaseIndex)
    {
        combat?.SetActionPhase(phaseIndex);
    }

    public void AE_NextPhase()
    {
        combat?.NextActionPhase();
    }

    public void AE_OpenBlockWindow()
    {
        combat?.SetBlockWindowOpen(true);
    }

    public void AE_CloseBlockWindow()
    {
        combat?.SetBlockWindowOpen(false);
    }

    public void AE_OpenParryWindow()
    {
        combat?.SetParryWindowOpen(true);
    }

    public void AE_CloseParryWindow()
    {
        combat?.SetParryWindowOpen(false);
    }

    public void AE_LockFacing()
    {
        combat?.SetFacingLocked(true);
    }

    public void AE_UnlockFacing()
    {
        combat?.SetFacingLocked(false);
    }

    public void AE_LockActionInput()
    {
        combat?.SetActionLocked(true);
    }

    public void AE_UnlockActionInput()
    {
        combat?.SetActionLocked(false);
    }

    public void AE_OpenInvuln()
    {
        combat?.SetInvincible(true);
    }

    public void AE_CloseInvuln()
    {
        combat?.SetInvincible(false);
    }

    public void AE_EndAction()
    {
        combat?.MarkActionFinishedFromEvent();
    }
}
