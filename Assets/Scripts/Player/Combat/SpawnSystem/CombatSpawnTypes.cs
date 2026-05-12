using System;
using UnityEngine;

public enum CombatSpawnTriggerEvent
{
    ActionStarted = 0,
    ActionPhaseStarted = 1,
    ActionHit = 2,
    ActionEnded = 3,
    ActionPhaseEnded = 4
}

public enum CombatSpawnOriginMode
{
    Owner = 0,
    HitPoint = 1,
    TargetCenter = 2
}

public enum CombatSpawnDirectionMode
{
    OwnerFacing = 0,
    HitDirection = 1,
    TowardTarget = 2,
    CustomLocal = 3
}

public enum CombatAttackSpawnMotionMode
{
    Static = 0,
    LinearVelocity = 1
}

[Serializable]
public sealed class CombatSpawnTriggerConfig
{
    public CombatSpawnTriggerEvent triggerEvent = CombatSpawnTriggerEvent.ActionHit;
    public CombatActionSO[] actions;
    public CombatTag[] requiredActionTags;
    public int requiredPhaseIndex = -1;

    public bool Matches(CombatActionSO action, int phaseIndex)
    {
        if (requiredPhaseIndex >= 0 && phaseIndex != requiredPhaseIndex)
            return false;

        if (actions != null && actions.Length > 0)
        {
            bool matchedAction = false;
            for (int i = 0; i < actions.Length; i++)
            {
                if (actions[i] == null)
                    continue;

                if (actions[i] == action)
                {
                    matchedAction = true;
                    break;
                }
            }

            if (!matchedAction)
                return false;
        }

        if (requiredActionTags != null && requiredActionTags.Length > 0)
        {
            if (action == null || !CombatSpawnUtility.HasAllTags(action.tags, requiredActionTags))
                return false;
        }

        return true;
    }
}

[Serializable]
public sealed class CombatSpawnTransformConfig
{
    public CombatSpawnOriginMode originMode = CombatSpawnOriginMode.Owner;
    public Vector2 localOffset = Vector2.zero;
    public Vector2 randomOffsetRange = Vector2.zero;
    public bool mirrorOffsetByFacing = true;
    public CombatSpawnDirectionMode directionMode = CombatSpawnDirectionMode.OwnerFacing;
    public Vector2 customDirection = Vector2.right;
    public bool alignRotationToDirection = true;
    public float rotationOffset = 0f;
    public float randomAngleJitter = 0f;
}

[Serializable]
public sealed class CombatSpawnBurstConfig
{
    [Min(1)] public int count = 1;
    public bool mirrorSpawn;
    [Min(0f)] public float interval = 0f;
    public float spreadAngle = 0f;
    public Vector2 spacing = Vector2.zero;
    public bool mirrorSpacingByFacing = true;
}

public readonly struct CombatSpawnTriggerRuntimeContext
{
    public readonly CombatController Owner;
    public readonly CombatSkillSO SourceSkill;
    public readonly CombatSkillSlot SourceSkillSlot;
    public readonly CombatActionSO SourceAction;
    public readonly int SourcePhaseIndex;
    public readonly bool HasHit;
    public readonly HitEvent Hit;

    public CombatSpawnTriggerRuntimeContext(
        CombatController owner,
        CombatSkillSO sourceSkill,
        CombatSkillSlot sourceSkillSlot,
        CombatActionSO sourceAction,
        int sourcePhaseIndex,
        bool hasHit,
        HitEvent hit)
    {
        Owner = owner;
        SourceSkill = sourceSkill;
        SourceSkillSlot = sourceSkillSlot;
        SourceAction = sourceAction;
        SourcePhaseIndex = sourcePhaseIndex;
        HasHit = hasHit;
        Hit = hit;
    }
}

public readonly struct CombatAttackSpawnLaunchData
{
    public readonly Vector2 Position;
    public readonly Quaternion Rotation;
    public readonly Vector2 Direction;
    public readonly int FacingSign;
    public readonly CombatController Owner;
    public readonly AttackData Attack;
    public readonly IHitstunReceiver AttackerStunReceiver;
    public readonly CombatSkillSO SourceSkill;
    public readonly CombatSkillSlot SourceSkillSlot;
    public readonly CombatActionSO SourceAction;
    public readonly int SourcePhaseIndex;
    public readonly bool IsDerivedAttack;

    public CombatAttackSpawnLaunchData(
        Vector2 position,
        Quaternion rotation,
        Vector2 direction,
        int facingSign,
        CombatController owner,
        AttackData attack,
        IHitstunReceiver attackerStunReceiver,
        CombatSkillSO sourceSkill,
        CombatSkillSlot sourceSkillSlot,
        CombatActionSO sourceAction,
        int sourcePhaseIndex,
        bool isDerivedAttack)
    {
        Position = position;
        Rotation = rotation;
        Direction = direction;
        FacingSign = facingSign;
        Owner = owner;
        Attack = attack;
        AttackerStunReceiver = attackerStunReceiver;
        SourceSkill = sourceSkill;
        SourceSkillSlot = sourceSkillSlot;
        SourceAction = sourceAction;
        SourcePhaseIndex = sourcePhaseIndex;
        IsDerivedAttack = isDerivedAttack;
    }
}

public static class CombatSpawnUtility
{
    public static int ResolveFacingSign(in CombatSpawnTriggerRuntimeContext context)
    {
        return ResolveFacingSign(context, facingSignOverride: 0);
    }

    public static int ResolveFacingSign(in CombatSpawnTriggerRuntimeContext context, int facingSignOverride)
    {
        if (facingSignOverride != 0)
            return facingSignOverride > 0 ? 1 : -1;

        if (context.HasHit && context.Hit.AttackFacingSign != 0)
            return context.Hit.AttackFacingSign > 0 ? 1 : -1;

        if (context.Owner != null && context.Owner.FacingSign != 0)
            return context.Owner.FacingSign > 0 ? 1 : -1;

        return 1;
    }

    public static Vector2 ResolveTargetPosition(in CombatSpawnTriggerRuntimeContext context)
    {
        if (context.HasHit)
        {
            if (context.Hit.Hurtbox != null)
                return context.Hit.Hurtbox.transform.position;
            if (context.Hit.Target != null)
                return context.Hit.Target.transform.position;
            return context.Hit.Point;
        }

        return context.Owner != null ? (Vector2)context.Owner.transform.position : Vector2.zero;
    }

    public static Vector2 ResolveSpawnPosition(
        in CombatSpawnTriggerRuntimeContext context,
        CombatSpawnTransformConfig config,
        Vector2 burstOffset)
    {
        return ResolveSpawnPosition(context, config, burstOffset, Vector2.zero, mirrorX: false);
    }

    public static Vector2 ResolveSpawnPosition(
        in CombatSpawnTriggerRuntimeContext context,
        CombatSpawnTransformConfig config,
        Vector2 burstOffset,
        bool mirrorX)
    {
        return ResolveSpawnPosition(context, config, burstOffset, Vector2.zero, mirrorX);
    }

    public static Vector2 ResolveSpawnPosition(
        in CombatSpawnTriggerRuntimeContext context,
        CombatSpawnTransformConfig config,
        Vector2 burstOffset,
        Vector2 randomOffset,
        bool mirrorX)
    {
        return ResolveSpawnPosition(context, config, burstOffset, randomOffset, mirrorX, facingSignOverride: 0);
    }

    public static Vector2 ResolveSpawnPosition(
        in CombatSpawnTriggerRuntimeContext context,
        CombatSpawnTransformConfig config,
        Vector2 burstOffset,
        Vector2 randomOffset,
        bool mirrorX,
        int facingSignOverride)
    {
        Vector2 basePosition = context.Owner != null ? (Vector2)context.Owner.transform.position : Vector2.zero;
        if (config != null)
        {
            switch (config.originMode)
            {
                case CombatSpawnOriginMode.HitPoint:
                    basePosition = context.HasHit ? context.Hit.Point : basePosition;
                    break;

                case CombatSpawnOriginMode.TargetCenter:
                    basePosition = ResolveTargetPosition(context);
                    break;

                case CombatSpawnOriginMode.Owner:
                default:
                    break;
            }
        }

        Vector2 offset = config != null ? config.localOffset : Vector2.zero;
        Vector2 resolvedRandomOffset = randomOffset;
        int facingSign = ResolveFacingSign(context, facingSignOverride);
        if (config != null && config.mirrorOffsetByFacing)
        {
            offset.x *= facingSign;
            resolvedRandomOffset.x *= facingSign;
        }

        Vector2 totalOffset = offset + burstOffset + resolvedRandomOffset;
        if (mirrorX)
            totalOffset.x = -totalOffset.x;

        return basePosition + totalOffset;
    }

    public static Vector2 ResolveDirection(
        in CombatSpawnTriggerRuntimeContext context,
        CombatSpawnTransformConfig config,
        Vector2 spawnPosition)
    {
        return ResolveDirection(context, config, spawnPosition, facingSignOverride: 0);
    }

    public static Vector2 ResolveDirection(
        in CombatSpawnTriggerRuntimeContext context,
        CombatSpawnTransformConfig config,
        Vector2 spawnPosition,
        int facingSignOverride)
    {
        int facingSign = ResolveFacingSign(context, facingSignOverride);
        Vector2 fallback = new Vector2(facingSign, 0f);
        if (fallback.sqrMagnitude <= 0.0001f)
            fallback = Vector2.right;

        if (config == null)
            return fallback;

        Vector2 direction = fallback;
        switch (config.directionMode)
        {
            case CombatSpawnDirectionMode.HitDirection:
                if (context.HasHit && context.Hit.AttackDirection.sqrMagnitude > 0.0001f)
                    direction = context.Hit.AttackDirection;
                break;

            case CombatSpawnDirectionMode.TowardTarget:
                Vector2 targetPosition = ResolveTargetPosition(context);
                Vector2 toTarget = targetPosition - spawnPosition;
                if (toTarget.sqrMagnitude > 0.0001f)
                    direction = toTarget;
                break;

            case CombatSpawnDirectionMode.CustomLocal:
                direction = config.customDirection.sqrMagnitude > 0.0001f ? config.customDirection : Vector2.right;
                direction.x = Mathf.Abs(direction.x) * facingSign;
                break;

            case CombatSpawnDirectionMode.OwnerFacing:
            default:
                break;
        }

        if (direction.sqrMagnitude <= 0.0001f)
            return fallback;

        return direction.normalized;
    }

    public static Vector2 ApplySpread(Vector2 direction, CombatSpawnBurstConfig burst, int index)
    {
        if (burst == null || burst.count <= 1 || Mathf.Abs(burst.spreadAngle) <= 0.0001f)
            return NormalizeOrRight(direction);

        float centeredIndex = index - ((burst.count - 1) * 0.5f);
        float step = burst.count > 1 ? burst.spreadAngle / (burst.count - 1) : 0f;
        return Rotate(direction, centeredIndex * step).normalized;
    }

    public static int ResolveSpawnCount(CombatSpawnBurstConfig burst)
    {
        return burst != null ? Mathf.Max(1, burst.count) : 1;
    }

    public static bool UsesSequentialScheduling(CombatSpawnBurstConfig burst)
    {
        return burst != null && burst.interval > 0f && burst.count > 1;
    }

    public static bool UsesProgressiveOffsets(CombatSpawnBurstConfig burst)
    {
        return burst != null && (burst.interval > 0f || burst.mirrorSpawn);
    }

    public static Vector2 ResolveBurstOffset(
        CombatSpawnBurstConfig burst,
        int index,
        int facingSign)
    {
        if (burst == null || burst.count <= 1 || burst.spacing.sqrMagnitude <= 0.0001f)
            return Vector2.zero;

        float centeredIndex = index - ((burst.count - 1) * 0.5f);
        Vector2 offset = burst.spacing * centeredIndex;
        if (burst.mirrorSpacingByFacing)
            offset.x *= facingSign;
        return offset;
    }

    public static Vector2 ResolveProgressiveOffset(
        CombatSpawnBurstConfig burst,
        int stepIndex,
        int facingSign)
    {
        if (burst == null || burst.spacing.sqrMagnitude <= 0.0001f)
            return Vector2.zero;

        Vector2 offset = burst.spacing * Mathf.Max(0, stepIndex);
        if (burst.mirrorSpacingByFacing)
            offset.x *= facingSign;
        return offset;
    }

    public static Quaternion ResolveRotation(Vector2 direction, CombatSpawnTransformConfig config)
    {
        return ResolveRotation(direction, config, 0f);
    }

    public static Quaternion ResolveRotation(Vector2 direction, CombatSpawnTransformConfig config, float randomAngleOffset)
    {
        float rotationOffset = (config != null ? config.rotationOffset : 0f) + randomAngleOffset;
        bool alignRotation = config == null || config.alignRotationToDirection;
        if (!alignRotation)
            return Quaternion.Euler(0f, 0f, rotationOffset);

        Vector2 resolvedDirection = NormalizeOrRight(direction);
        float angle = Mathf.Atan2(resolvedDirection.y, resolvedDirection.x) * Mathf.Rad2Deg;
        return Quaternion.Euler(0f, 0f, angle + rotationOffset);
    }

    public static Vector2 ResolveRandomOffset(CombatSpawnTransformConfig config)
    {
        if (config == null)
            return Vector2.zero;

        Vector2 range = config.randomOffsetRange;
        if (range.sqrMagnitude <= 0.0001f)
            return Vector2.zero;

        return new Vector2(
            RandomManager.RangeFloat(-Mathf.Abs(range.x), Mathf.Abs(range.x), RandomStream.Fx),
            RandomManager.RangeFloat(-Mathf.Abs(range.y), Mathf.Abs(range.y), RandomStream.Fx));
    }

    public static float ResolveRandomAngleOffset(CombatSpawnTransformConfig config)
    {
        if (config == null)
            return 0f;

        float jitter = Mathf.Abs(config.randomAngleJitter);
        if (jitter <= 0.0001f)
            return 0f;

        return RandomManager.RangeFloat(-jitter, jitter, RandomStream.Fx);
    }

    public static bool HasAllTags(CombatTag[] actionTags, CombatTag[] requiredTags)
    {
        if (requiredTags == null || requiredTags.Length == 0)
            return true;
        if (actionTags == null || actionTags.Length == 0)
            return false;

        for (int requiredIndex = 0; requiredIndex < requiredTags.Length; requiredIndex++)
        {
            bool found = false;
            CombatTag requiredTag = requiredTags[requiredIndex];
            for (int actionTagIndex = 0; actionTagIndex < actionTags.Length; actionTagIndex++)
            {
                if (actionTags[actionTagIndex] == requiredTag)
                {
                    found = true;
                    break;
                }
            }

            if (!found)
                return false;
        }

        return true;
    }

    private static Vector2 Rotate(Vector2 value, float angleDegrees)
    {
        float radians = angleDegrees * Mathf.Deg2Rad;
        float sin = Mathf.Sin(radians);
        float cos = Mathf.Cos(radians);
        return new Vector2(
            (value.x * cos) - (value.y * sin),
            (value.x * sin) + (value.y * cos));
    }

    private static Vector2 NormalizeOrRight(Vector2 value)
    {
        if (value.sqrMagnitude <= 0.0001f)
            return Vector2.right;
        return value.normalized;
    }
}
