using UnityEngine;

public sealed class CombatAudioAnimationEvents : MonoBehaviour
{
    [SerializeField] private CombatAudioEmitter emitter;

    private void Awake()
    {
        if (emitter == null)
            emitter = GetComponentInParent<CombatAudioEmitter>(true);
    }

    public void AE_AttackSwing()
    {
        emitter?.AE_AttackSwing();
    }

    public void AE_SkillCast()
    {
        emitter?.AE_SkillCast();
    }
}
