using System;
using UnityEngine;

public enum DamageType
{
    Physical = 0,
    Fire = 1,
    Thunder = 2,
    Ice = 3
}

public enum ElementType
{
    Fire = 0,
    Thunder = 1,
    Ice = 2
}

public enum StatusType
{
    None = 0,
    Poison = 1
}

[Serializable]
public struct HitDamageBreakdown
{
    [Min(0f)] public float physical;
    [Min(0f)] public float fire;
    [Min(0f)] public float thunder;
    [Min(0f)] public float ice;

    public HitDamageBreakdown(float physical, float fire, float thunder, float ice)
    {
        this.physical = Mathf.Max(0f, physical);
        this.fire = Mathf.Max(0f, fire);
        this.thunder = Mathf.Max(0f, thunder);
        this.ice = Mathf.Max(0f, ice);
    }

    public float Total => physical + fire + thunder + ice;

    public float Get(DamageType damageType)
    {
        return damageType switch
        {
            DamageType.Fire => fire,
            DamageType.Thunder => thunder,
            DamageType.Ice => ice,
            _ => physical
        };
    }
}

[Serializable]
public struct ElementalEffectDefinition
{
    public ElementType elementType;

    [Header("Burn")]
    [Min(0f)] public float burnDamagePerTick;
    [Min(0.01f)] public float burnTickInterval;
    [Min(0f)] public float burnDuration;

    [Header("Shock")]
    [Min(0f)] public float shockBuildUp;
    [Min(0f)] public float shockTriggerDamage;

    [Header("Frost")]
    [Min(0f)] public float frostBuildUp;

    public bool HasMeaningfulValue
    {
        get
        {
            return elementType switch
            {
                ElementType.Fire => burnDamagePerTick > 0f && burnDuration > 0f,
                ElementType.Thunder => shockBuildUp > 0f || shockTriggerDamage > 0f,
                ElementType.Ice => frostBuildUp > 0f,
                _ => false
            };
        }
    }

    public float ResolveBurnTickInterval()
    {
        return Mathf.Max(0.01f, burnTickInterval);
    }
}

public readonly struct ResolvedElementalEffect
{
    public readonly int SourceKey;
    public readonly int AttackerInstanceId;
    public readonly bool CanCritical;
    public readonly float CriticalChance;
    public readonly float CriticalMultiplier;
    public readonly float FreezeDurationMultiplier;
    public readonly float FrostSlowMultiplier;
    public readonly ElementalEffectDefinition Definition;

    public ResolvedElementalEffect(
        int sourceKey,
        int attackerInstanceId,
        bool canCritical,
        float criticalChance,
        float criticalMultiplier,
        float freezeDurationMultiplier,
        float frostSlowMultiplier,
        ElementalEffectDefinition definition)
    {
        SourceKey = sourceKey;
        AttackerInstanceId = attackerInstanceId;
        CanCritical = canCritical;
        CriticalChance = Mathf.Clamp01(criticalChance);
        CriticalMultiplier = Mathf.Max(1f, criticalMultiplier);
        FreezeDurationMultiplier = Mathf.Max(0.01f, freezeDurationMultiplier);
        FrostSlowMultiplier = Mathf.Max(0f, frostSlowMultiplier);
        Definition = definition;
    }
}
