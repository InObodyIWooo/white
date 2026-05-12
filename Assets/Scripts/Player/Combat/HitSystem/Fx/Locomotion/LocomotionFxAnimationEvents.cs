using UnityEngine;

public sealed class LocomotionFxAnimationEvents : MonoBehaviour
{
    [SerializeField] private LocomotionFxEmitter emitter;

    private void Awake()
    {
        if (emitter == null)
            emitter = GetComponentInParent<LocomotionFxEmitter>(true);
    }

    public void AE_FxPlay(int fxId)
    {
        emitter?.Play((LocomotionFxId)fxId);
    }

    public void AE_RunStepL()
    {
        emitter?.PlayRunStepLeft();
    }

    public void AE_RunStepR()
    {
        emitter?.PlayRunStepRight();
    }

    public void AE_DashStart()
    {
        emitter?.PlayDashStart();
    }

    public void AE_DashEnd()
    {
        emitter?.PlayDashEnd();
    }

    public void AE_RollStart()
    {
        emitter?.PlayRollStart();
    }

    public void AE_RollEnd()
    {
        emitter?.PlayRollEnd();
    }

    public void AE_BackstepStart()
    {
        emitter?.PlayBackstepStart();
    }

    public void AE_BackstepEnd()
    {
        emitter?.PlayBackstepEnd();
    }
}
