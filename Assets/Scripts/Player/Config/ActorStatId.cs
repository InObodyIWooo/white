using System;
using UnityEngine;

public enum ActorStatId
{
    MaxHealth = 0,
    RunSpeed = 1,
    DashSpeed = 2,
    CritChance = 3,
    CritDamage = 4,
    AttackSpeedRate = 5,
    ChargeTimeRate = 6,
    EnergyGainRate = 7,
    ManaPointMax = 8,
    ManaChargeThreshold = 9,
    LifeStealRate = 10,
    FireDamageRate = 11,
    ThunderDamageRate = 12,
    IceDamageRate = 13,
    BurnDamageRate = 14,
    BurnDurationRate = 15,
    ShockBuildUpRate = 16,
    ShockTriggerDamageRate = 17,
    FrostBuildUpRate = 18,
    FreezeDurationRate = 19,
    FrostSlowRate = 20,
    PoisonBuildUpRate = 21
}

public enum ActorStatModifierOperation
{
    AddFlat = 0,
    AddPercentBase = 1,
    Multiply = 2,
    Override = 3
}

[Serializable]
public struct ActorStatModifierDefinition
{
    public ActorStatId statId;
    public ActorStatModifierOperation operation;
    public float value;
}

public readonly struct ActorStatModifier
{
    public ActorStatId StatId { get; }
    public ActorStatModifierOperation Operation { get; }
    public float Value { get; }

    public ActorStatModifier(ActorStatId statId, ActorStatModifierOperation operation, float value)
    {
        StatId = statId;
        Operation = operation;
        Value = value;
    }
}

public static class ActorStatIdUtility
{
    public static float GetDefaultBaseValue(ActorStatId statId)
    {
        return statId switch
        {
            ActorStatId.MaxHealth => 100f,
            ActorStatId.RunSpeed => 0f,
            ActorStatId.DashSpeed => 0f,
            ActorStatId.CritChance => 0f,
            ActorStatId.CritDamage => 1.5f,
            ActorStatId.AttackSpeedRate => 1f,
            ActorStatId.ChargeTimeRate => 1f,
            ActorStatId.EnergyGainRate => 0f,
            ActorStatId.ManaPointMax => 0f,
            ActorStatId.ManaChargeThreshold => 100f,
            ActorStatId.LifeStealRate => 0f,
            ActorStatId.FireDamageRate => 0f,
            ActorStatId.ThunderDamageRate => 0f,
            ActorStatId.IceDamageRate => 0f,
            ActorStatId.BurnDamageRate => 0f,
            ActorStatId.BurnDurationRate => 1f,
            ActorStatId.ShockBuildUpRate => 0f,
            ActorStatId.ShockTriggerDamageRate => 0f,
            ActorStatId.FrostBuildUpRate => 0f,
            ActorStatId.FreezeDurationRate => 1f,
            ActorStatId.FrostSlowRate => 1f,
            ActorStatId.PoisonBuildUpRate => 0f,
            _ => 0f
        };
    }

    public static ActorStatId ToActorStatId(PlayerStatModifierId statId)
    {
        return statId switch
        {
            PlayerStatModifierId.MaxHealth => ActorStatId.MaxHealth,
            PlayerStatModifierId.RunSpeed => ActorStatId.RunSpeed,
            PlayerStatModifierId.DashSpeed => ActorStatId.DashSpeed,
            _ => ActorStatId.MaxHealth
        };
    }

    public static bool TryToLegacyStatId(ActorStatId statId, out PlayerStatModifierId legacyStatId)
    {
        switch (statId)
        {
            case ActorStatId.MaxHealth:
                legacyStatId = PlayerStatModifierId.MaxHealth;
                return true;

            case ActorStatId.RunSpeed:
                legacyStatId = PlayerStatModifierId.RunSpeed;
                return true;

            case ActorStatId.DashSpeed:
                legacyStatId = PlayerStatModifierId.DashSpeed;
                return true;

            default:
                legacyStatId = default;
                return false;
        }
    }

    public static float ClampValue(ActorStatId statId, float value)
    {
        return statId switch
        {
            ActorStatId.MaxHealth => Mathf.Max(1f, value),
            ActorStatId.RunSpeed => Mathf.Max(0f, value),
            ActorStatId.DashSpeed => Mathf.Max(0f, value),
            ActorStatId.CritChance => Mathf.Clamp01(value),
            ActorStatId.CritDamage => Mathf.Max(1f, value),
            ActorStatId.AttackSpeedRate => Mathf.Max(0.01f, value),
            ActorStatId.ChargeTimeRate => Mathf.Max(0.01f, value),
            ActorStatId.EnergyGainRate => Mathf.Max(0f, value),
            ActorStatId.ManaPointMax => Mathf.Max(0f, value),
            ActorStatId.ManaChargeThreshold => Mathf.Max(1f, value),
            ActorStatId.LifeStealRate => Mathf.Max(0f, value),
            ActorStatId.FireDamageRate => Mathf.Max(0f, value),
            ActorStatId.ThunderDamageRate => Mathf.Max(0f, value),
            ActorStatId.IceDamageRate => Mathf.Max(0f, value),
            ActorStatId.BurnDamageRate => Mathf.Max(0f, value),
            ActorStatId.BurnDurationRate => Mathf.Max(0.01f, value),
            ActorStatId.ShockBuildUpRate => Mathf.Max(0f, value),
            ActorStatId.ShockTriggerDamageRate => Mathf.Max(0f, value),
            ActorStatId.FrostBuildUpRate => Mathf.Max(0f, value),
            ActorStatId.FreezeDurationRate => Mathf.Max(0.01f, value),
            ActorStatId.FrostSlowRate => Mathf.Max(0f, value),
            ActorStatId.PoisonBuildUpRate => Mathf.Max(0f, value),
            _ => value
        };
    }
}
