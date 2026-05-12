using UnityEngine;

public sealed class HitContext
{
    public readonly HitEvent Hit;
    public readonly GameObject Target;
    public readonly DamageReceiver Receiver;

    public float DamageMultiplier = 1f;
    public float HitstunMultiplier = 1f;
    public float ImpactMultiplier = 1f;
    public float CameraShakeMultiplier = 1f;
    public float KnockbackMultiplier = 1f;
    public float HitstopMultiplier = 1f;

    public GuardResolveType GuardType = GuardResolveType.None;
    public bool Consumed;

    public HitContext(HitEvent hit, GameObject target, DamageReceiver receiver)
    {
        Hit = hit;
        Target = target;
        Receiver = receiver;
    }
}
