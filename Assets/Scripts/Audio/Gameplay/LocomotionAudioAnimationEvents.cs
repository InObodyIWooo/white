using UnityEngine;

public sealed class LocomotionAudioAnimationEvents : MonoBehaviour
{
    [SerializeField] private LocomotionAudioEmitter emitter;

    private void Awake()
    {
        if (emitter == null)
            emitter = GetComponentInParent<LocomotionAudioEmitter>(true);
    }

    public void AE_FootstepL() => emitter?.PlayFootstepLeft();
    public void AE_FootstepR() => emitter?.PlayFootstepRight();
    public void AE_DashStart() => emitter?.PlayDashStart();
    public void AE_DashEnd() => emitter?.PlayDashEnd();
    public void AE_RollStart() => emitter?.PlayRollStart();
    public void AE_RollEnd() => emitter?.PlayRollEnd();
    public void AE_BackstepStart() => emitter?.PlayBackstepStart();
    public void AE_BackstepEnd() => emitter?.PlayBackstepEnd();
}
