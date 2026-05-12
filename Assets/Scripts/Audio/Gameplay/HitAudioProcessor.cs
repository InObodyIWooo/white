using UnityEngine;

public sealed class HitAudioProcessor : HitResultProcessorBase
{
    [Header("Clips")]
    [SerializeField] private AudioClip hitClip;
    [SerializeField] private AudioClip blockClip;
    [SerializeField] private AudioClip parryClip;

    [Header("Rules")]
    [SerializeField] private bool playGuardResultAudio = false;

    [Header("Playback")]
    [SerializeField] private Transform anchor;
    [SerializeField] private Vector3 offset;
    [SerializeField] private bool spatial;
    [SerializeField, Min(0f)] private float volumeScale = 1f;
    [SerializeField, Min(0f)] private float pitch = 1f;

    public override void Process(HitResult result, HitContext context)
    {
        AudioClip clip = ResolveClip(result, context);
        if (clip == null)
            return;

        Vector3 pos = anchor != null ? anchor.TransformPoint(offset) : transform.TransformPoint(offset);
        AudioManager.PlayClipGlobal(clip, pos, spatial, volumeScale, pitch);
    }

    private AudioClip ResolveClip(HitResult result, HitContext context)
    {
        return result.GuardType switch
        {
            GuardResolveType.Parry => playGuardResultAudio ? ResolveGuardClip(context, parry: true) : null,
            GuardResolveType.Block => playGuardResultAudio ? ResolveGuardClip(context, parry: false) : null,
            _ => ShouldPlayHit(result) ? hitClip : null
        };
    }

    private AudioClip ResolveGuardClip(HitContext context, bool parry)
    {
        GuardFeatureSO guardFeature = context?.Receiver?.OwnerCombat?.Context?.ActiveGuardFeature;
        if (guardFeature != null)
        {
            AudioClip skillClip = parry ? guardFeature.PickParrySuccessAudioClip() : guardFeature.PickBlockSuccessAudioClip();
            if (skillClip != null)
                return skillClip;
        }

        return parry ? parryClip : blockClip;
    }

    private static bool ShouldPlayHit(HitResult result)
    {
        if (result.Damage > 0f)
            return true;
        if (result.Hitstun > 0f)
            return true;
        return result.Knockback.sqrMagnitude > 0.0001f;
    }
}
