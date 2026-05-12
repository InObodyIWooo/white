using System.Collections.Generic;
using UnityEngine;

public readonly struct HitGameplayPayload
{
    public readonly float Damage;
    public readonly float Hitstun;
    public readonly float Impact;
    public readonly Vector2 Knockback;
    public readonly KnockbackLevel KnockbackLevel;
    public readonly KnockbackApplyMode KnockbackApplyMode;
    public readonly GuardResolveType GuardType;

    public HitGameplayPayload(float damage, float hitstun, float impact, Vector2 knockback, KnockbackLevel knockbackLevel, KnockbackApplyMode knockbackApplyMode, GuardResolveType guardType)
    {
        Damage = damage;
        Hitstun = hitstun;
        Impact = impact;
        Knockback = knockback;
        KnockbackLevel = knockbackLevel;
        KnockbackApplyMode = knockbackApplyMode;
        GuardType = guardType;
    }
}

public readonly struct HitPresentationPayload
{
    public readonly float Hitstop;
    public readonly float CameraShakePower;

    public HitPresentationPayload(float hitstop, float cameraShakePower)
    {
        Hitstop = hitstop;
        CameraShakePower = cameraShakePower;
    }
}

public sealed class HitPipelineContext
{
    public readonly HitContext LegacyContext;
    public readonly DamageReceiver Receiver;
    public readonly CombatController TargetCombat;
    public readonly List<string> StageTrace = new();

    public bool Consumed;
    public string ConsumedReason;
    public bool GuardResolved;
    public bool ReactionApplied;
    public HitResult Result;

    public HitPipelineContext(HitContext legacyContext, DamageReceiver receiver, CombatController targetCombat)
    {
        LegacyContext = legacyContext;
        Receiver = receiver;
        TargetCombat = targetCombat;
    }

    public void AddTrace(string stage, string note)
    {
        StageTrace.Add($"[{stage}] {note}");
    }

    public void Consume(string reason)
    {
        Consumed = true;
        ConsumedReason = reason;
    }
}

public readonly struct HitPipelineResolveOutput
{
    public readonly bool Consumed;
    public readonly string ConsumedReason;
    public readonly HitResult Result;
    public readonly HitGameplayPayload Gameplay;
    public readonly HitPresentationPayload Presentation;
    public readonly bool ReactionApplied;
    public readonly IReadOnlyList<string> StageTrace;

    public HitPipelineResolveOutput(HitPipelineContext context)
    {
        Consumed = context != null && context.Consumed;
        ConsumedReason = context != null ? context.ConsumedReason : string.Empty;
        Result = context != null ? context.Result : default;
        ReactionApplied = context != null && context.ReactionApplied;

        if (context != null)
        {
            Gameplay = new HitGameplayPayload(
                context.Result.Damage,
                context.Result.Hitstun,
                context.Result.Impact,
                context.Result.Knockback,
                context.Result.KnockbackLevel,
                context.Result.KnockbackApplyMode,
                context.Result.GuardType);

            Presentation = new HitPresentationPayload(
                context.Result.Hitstop,
                context.Result.CameraShakePower);

            StageTrace = context.StageTrace;
        }
        else
        {
            Gameplay = default;
            Presentation = default;
            StageTrace = null;
        }
    }
}
