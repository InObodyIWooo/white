using System;
using UnityEngine;

[Serializable]
public readonly struct HitResult
{
    public readonly HitEvent Hit;
    public readonly GameObject Target;
    public readonly float Damage;
    public readonly HitDamageBreakdown DamageBreakdown;
    public readonly DamageType PrimaryDamageType;
    public readonly bool IsCritical;
    public readonly float CriticalMultiplier;
    public readonly float Hitstun;
    public readonly float Impact;
    public readonly float CameraShakePower;
    public readonly Vector2 Knockback;
    public readonly KnockbackLevel KnockbackLevel;
    public readonly KnockbackApplyMode KnockbackApplyMode;
    public readonly float Hitstop;
    public readonly GuardResolveType GuardType;
    public readonly StatusType StatusType;
    public readonly float StatusBuildUp;
    public readonly ResolvedElementalEffect[] ElementalEffects;
    public readonly float LifeStealAmount;

    public HitResult(
        HitEvent hit,
        GameObject target,
        float damage,
        float hitstun,
        float impact,
        float cameraShakePower,
        Vector2 knockback,
        KnockbackLevel knockbackLevel,
        KnockbackApplyMode knockbackApplyMode,
        float hitstop,
        GuardResolveType guardType,
        HitDamageBreakdown damageBreakdown,
        DamageType primaryDamageType,
        bool isCritical,
        float criticalMultiplier,
        StatusType statusType,
        float statusBuildUp,
        ResolvedElementalEffect[] elementalEffects,
        float lifeStealAmount)
    {
        Hit = hit;
        Target = target;
        Damage = damage;
        DamageBreakdown = damageBreakdown;
        PrimaryDamageType = primaryDamageType;
        IsCritical = isCritical;
        CriticalMultiplier = criticalMultiplier;
        Hitstun = hitstun;
        Impact = impact;
        CameraShakePower = cameraShakePower;
        Knockback = knockback;
        KnockbackLevel = knockbackLevel;
        KnockbackApplyMode = knockbackApplyMode;
        Hitstop = hitstop;
        GuardType = guardType;
        StatusType = statusType;
        StatusBuildUp = statusBuildUp;
        ElementalEffects = elementalEffects;
        LifeStealAmount = lifeStealAmount;
    }
}
