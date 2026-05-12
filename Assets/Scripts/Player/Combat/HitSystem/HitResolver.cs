using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class HitResolver : MonoBehaviour
{
    [Header("Multipliers")]
    [SerializeField, Min(0f)] private float damageMultiplier = 1f;
    [SerializeField, Min(0f)] private float hitstunMultiplier = 1f;
    [SerializeField, Min(0f)] private float impactMultiplier = 1f;
    [SerializeField, Min(0f)] private float cameraShakeMultiplier = 1f;
    [SerializeField, Min(0f)] private float knockbackMultiplier = 1f;
    [SerializeField, Min(0f)] private float hitstopMultiplier = 1f;

    private static readonly ResolvedElementalEffect[] EmptyElementalEffects = Array.Empty<ResolvedElementalEffect>();

    public HitResult Resolve(HitEvent hit, GameObject target)
    {
        return Resolve(hit, target, 1f, 1f, 1f, 1f, 1f, 1f, GuardResolveType.None);
    }

    public HitResult Resolve(HitContext ctx)
    {
        if (ctx == null)
            return ResolveDefault(default, null);

        return Resolve(
            ctx.Hit,
            ctx.Target,
            ctx.DamageMultiplier,
            ctx.HitstunMultiplier,
            ctx.ImpactMultiplier,
            ctx.CameraShakeMultiplier,
            ctx.KnockbackMultiplier,
            ctx.HitstopMultiplier,
            ctx.GuardType);
    }

    public HitResult Resolve(
        HitEvent hit,
        GameObject target,
        float damageMul,
        float hitstunMul,
        float impactMul,
        float cameraShakeMul,
        float knockbackMul,
        float hitstopMul,
        GuardResolveType guardType)
    {
        KnockbackProfileSO knockbackProfile = hit.Attack.knockbackProfile;
        KnockbackApplyMode applyMode = knockbackProfile != null ? knockbackProfile.applyMode : KnockbackApplyMode.Additive;
        KnockbackLevel knockbackLevel = ResolveKnockbackLevel(hit, target);
        float finalDamageMul = Mathf.Max(0f, damageMultiplier * damageMul);
        float finalHitstunMul = Mathf.Max(0f, hitstunMultiplier * hitstunMul);
        float finalImpactMul = Mathf.Max(0f, impactMultiplier * impactMul);
        float finalCameraShakeMul = Mathf.Max(0f, cameraShakeMultiplier * cameraShakeMul);
        float finalKnockbackMul = Mathf.Max(0f, knockbackMultiplier * knockbackMul);
        float finalHitstopMul = Mathf.Max(0f, hitstopMultiplier * hitstopMul);

        float damage = Mathf.Max(0f, hit.Attack.damage * finalDamageMul);
        float hitstun = Mathf.Max(0f, hit.Attack.hitstun * finalHitstunMul);
        float impact = Mathf.Max(0f, hit.Attack.impactPower * finalImpactMul);
        float cameraShakePower = ResolveCameraShakePower(hit.Attack) * finalCameraShakeMul;
        Vector2 knockback = ResolveKnockback(hit, target, knockbackLevel) * finalKnockbackMul;
        knockbackLevel = ResolveScaledKnockbackLevel(knockbackLevel, finalKnockbackMul, knockback);
        float hitstop = Mathf.Max(0f, hit.Attack.hitstop * finalHitstopMul);
        ResolveCombatModifiers(
            hit,
            damage,
            out float totalDamage,
            out HitDamageBreakdown breakdown,
            out DamageType primaryDamageType,
            out bool isCritical,
            out float criticalMultiplier,
            out ResolvedElementalEffect[] elementalEffects,
            out float lifeStealAmount);

        return new HitResult(
            hit,
            target,
            totalDamage,
            hitstun,
            impact,
            cameraShakePower,
            knockback,
            knockbackLevel,
            applyMode,
            hitstop,
            guardType,
            breakdown,
            primaryDamageType,
            isCritical,
            criticalMultiplier,
            StatusType.None,
            0f,
            elementalEffects,
            lifeStealAmount);
    }

    public static HitResult ResolveDefault(HitEvent hit, GameObject target)
    {
        KnockbackProfileSO knockbackProfile = hit.Attack.knockbackProfile;
        KnockbackApplyMode applyMode = knockbackProfile != null ? knockbackProfile.applyMode : KnockbackApplyMode.Additive;
        KnockbackLevel knockbackLevel = ResolveKnockbackLevelDefault(hit, target);
        Vector2 knockback = ResolveKnockbackDefault(hit, target, knockbackLevel);
        float impact = hit.Attack.impactPower;
        ResolveCombatModifiers(
            hit,
            Mathf.Max(0f, hit.Attack.damage),
            out float totalDamage,
            out HitDamageBreakdown breakdown,
            out DamageType primaryDamageType,
            out bool isCritical,
            out float criticalMultiplier,
            out ResolvedElementalEffect[] elementalEffects,
            out float lifeStealAmount);

        return new HitResult(
            hit,
            target,
            totalDamage,
            hit.Attack.hitstun,
            impact,
            ResolveCameraShakePower(hit.Attack),
            knockback,
            knockbackLevel,
            applyMode,
            hit.Attack.hitstop,
            GuardResolveType.None,
            breakdown,
            primaryDamageType,
            isCritical,
            criticalMultiplier,
            StatusType.None,
            0f,
            elementalEffects,
            lifeStealAmount);
    }

    public static HitResult ResolveDefault(HitContext ctx)
    {
        if (ctx == null)
            return ResolveDefault(default, null);

        HitResult baseResult = ResolveDefault(ctx.Hit, ctx.Target);
        float resolvedDamageMultiplier = Mathf.Max(0f, ctx.DamageMultiplier);
        HitDamageBreakdown scaledBreakdown = ScaleDamageBreakdown(baseResult.DamageBreakdown, resolvedDamageMultiplier);
        return new HitResult(
            baseResult.Hit,
            baseResult.Target,
            scaledBreakdown.Total,
            baseResult.Hitstun * Mathf.Max(0f, ctx.HitstunMultiplier),
            baseResult.Impact * Mathf.Max(0f, ctx.ImpactMultiplier),
            baseResult.CameraShakePower * Mathf.Max(0f, ctx.CameraShakeMultiplier),
            baseResult.Knockback * Mathf.Max(0f, ctx.KnockbackMultiplier),
            ResolveScaledKnockbackLevel(baseResult.KnockbackLevel, ctx.KnockbackMultiplier, baseResult.Knockback * Mathf.Max(0f, ctx.KnockbackMultiplier)),
            baseResult.KnockbackApplyMode,
            baseResult.Hitstop * Mathf.Max(0f, ctx.HitstopMultiplier),
            ctx.GuardType,
            scaledBreakdown,
            baseResult.PrimaryDamageType,
            baseResult.IsCritical,
            baseResult.CriticalMultiplier,
            StatusType.None,
            0f,
            baseResult.ElementalEffects,
            baseResult.LifeStealAmount * resolvedDamageMultiplier);
    }

    private Vector2 ResolveKnockback(HitEvent hit, GameObject target, KnockbackLevel knockbackLevel)
    {
        return ResolveKnockbackDefault(hit, target, knockbackLevel);
    }

    private static KnockbackLevel ResolveKnockbackLevelDefault(HitEvent hit, GameObject target)
    {
        KnockbackProfileSO profile = hit.Attack.knockbackProfile;
        if (profile == null)
            return KnockbackLevel.None;

        KnockbackLevel attackLevel = profile.level;
        KnockbackResistanceLevel resistanceLevel = ResolveTargetKnockbackResistance(target);
        return KnockbackLevelUtility.ResolveAgainstResistance(attackLevel, resistanceLevel);
    }

    private static Vector2 ResolveKnockbackDefault(HitEvent hit, GameObject target, KnockbackLevel knockbackLevel)
    {
        KnockbackProfileSO profile = hit.Attack.knockbackProfile;
        if (profile == null || knockbackLevel == KnockbackLevel.None)
            return Vector2.zero;

        Vector2 kb = profile.knockback;
        Vector2 resolved;
        switch (profile.directionMode)
        {
            case KnockbackDirectionMode.AttackVector:
                resolved = ResolveFromAttackVector(kb, hit.AttackDirection);
                break;

            case KnockbackDirectionMode.AttackerDir:
                kb.x = Mathf.Abs(kb.x) * ResolveSign(kb.x, 1f) * ResolveAttackerSignX(hit);
                resolved = kb;
                break;

            case KnockbackDirectionMode.AwayFromAttackerX:
                kb.x = Mathf.Abs(kb.x) * ResolveSign(kb.x, 1f) * ResolveAwayFromAttackerSignX(hit, target);
                resolved = kb;
                break;

            default:
                resolved = kb;
                break;
        }

        resolved = ApplyRandomVariance(resolved, profile);
        float scale = KnockbackLevelUtility.GetScale(profile.level, knockbackLevel);
        return resolved * scale;
    }

    private static Vector2 ResolveFromAttackVector(Vector2 knockback, Vector2 attackDirection)
    {
        if (attackDirection.sqrMagnitude <= 0.0001f)
            return knockback;

        float profileXSign = ResolveSign(knockback.x, 1f);
        float directionSignX = Mathf.Abs(attackDirection.x) > 0.0001f ? Mathf.Sign(attackDirection.x) : 1f;
        float signX = profileXSign * directionSignX;
        float signY = Mathf.Abs(attackDirection.y) > 0.0001f ? Mathf.Sign(attackDirection.y) : ResolveSign(knockback.y, 1f);
        return new Vector2(Mathf.Abs(knockback.x) * signX, Mathf.Abs(knockback.y) * signY);
    }

    private static float ResolveSign(float value, float fallbackSign)
    {
        if (Mathf.Abs(value) > 0.0001f)
            return Mathf.Sign(value);
        return fallbackSign >= 0f ? 1f : -1f;
    }

    private static float ResolveAttackerSignX(HitEvent hit)
    {
        if (hit.Attacker is ICombatFacingProvider facingProvider && facingProvider.FacingSign != 0)
            return facingProvider.FacingSign >= 0 ? 1f : -1f;

        if (hit.AttackFacingSign != 0)
            return hit.AttackFacingSign >= 0 ? 1f : -1f;

        if (Mathf.Abs(hit.AttackDirection.x) > 0.0001f)
            return hit.AttackDirection.x >= 0f ? 1f : -1f;

        return 1f;
    }

    private static float ResolveAwayFromAttackerSignX(HitEvent hit, GameObject target)
    {
        if (target == null)
            return ResolveAttackerSignX(hit);

        Vector2 sourcePos = hit.SourcePosition;
        if (sourcePos == Vector2.zero && hit.Attacker != null)
            sourcePos = hit.Attacker.transform.position;

        float deltaX = target.transform.position.x - sourcePos.x;
        if (Mathf.Abs(deltaX) <= 0.0001f)
            return ResolveAttackerSignX(hit);

        return deltaX > 0f ? 1f : -1f;
    }

    private static Vector2 ApplyRandomVariance(Vector2 knockback, KnockbackProfileSO profile)
    {
        if (profile == null)
            return knockback;

        float variance = Mathf.Max(0f, profile.randomVariance);
        if (variance <= 0f)
            return knockback;

        float scale = 1f + RandomManager.RangeFloat(-variance, variance, RandomStream.Combat);
        if (scale < 0f)
            scale = 0f;

        return knockback * scale;
    }

    private KnockbackLevel ResolveKnockbackLevel(HitEvent hit, GameObject target)
    {
        return ResolveKnockbackLevelDefault(hit, target);
    }

    private static KnockbackLevel ResolveScaledKnockbackLevel(KnockbackLevel knockbackLevel, float multiplier, Vector2 knockback)
    {
        if (knockback.sqrMagnitude <= 0.0001f)
            return KnockbackLevel.None;

        return KnockbackLevelUtility.Scale(knockbackLevel, multiplier);
    }

    private static KnockbackResistanceLevel ResolveTargetKnockbackResistance(GameObject target)
    {
        IHitKnockbackResistanceProvider provider = FindInterfaceInParents<IHitKnockbackResistanceProvider>(target);
        return provider != null ? provider.CurrentKnockbackResistance : KnockbackResistanceLevel.None;
    }

    private static TInterface FindInterfaceInParents<TInterface>(GameObject target) where TInterface : class
    {
        if (target == null)
            return null;

        MonoBehaviour[] behaviours = target.GetComponentsInParent<MonoBehaviour>(true);
        for (int i = 0; i < behaviours.Length; i++)
        {
            if (behaviours[i] is TInterface result)
                return result;
        }

        return null;
    }

    private static float ResolveCameraShakePower(AttackData attack)
    {
        return Mathf.Max(0f, attack.cameraShakePower);
    }

    private static void ResolveCombatModifiers(
        HitEvent hit,
        float scaledBaseDamage,
        out float totalDamage,
        out HitDamageBreakdown breakdown,
        out DamageType primaryDamageType,
        out bool isCritical,
        out float criticalMultiplier,
        out ResolvedElementalEffect[] elementalEffects,
        out float lifeStealAmount)
    {
        primaryDamageType = hit.Attack.damageType;
        CombatController attacker = hit.Attacker;
        CombatEntryController entryController = attacker != null ? attacker.EntryController : null;
        CombatEntryQuery query = ResolveEntryQuery(hit, attacker, entryController);

        bool canCritical = !hit.Attack.disableCritical;
        float critChance = canCritical ? ResolveAttackerStat(attacker, entryController, query, ActorStatId.CritChance) : 0f;
        float critDamage = canCritical ? ResolveAttackerStat(attacker, entryController, query, ActorStatId.CritDamage) : 1f;
        criticalMultiplier = canCritical && RandomManager.Chance(critChance, RandomStream.Combat)
            ? Mathf.Max(1f, critDamage)
            : 1f;
        isCritical = criticalMultiplier > 1f;

        float directDamage = Mathf.Max(0f, scaledBaseDamage * criticalMultiplier);
        float fireRate = ResolveAttackerStat(attacker, entryController, query, ActorStatId.FireDamageRate);
        float thunderRate = ResolveAttackerStat(attacker, entryController, query, ActorStatId.ThunderDamageRate);
        float iceRate = ResolveAttackerStat(attacker, entryController, query, ActorStatId.IceDamageRate);
        breakdown = BuildDamageBreakdown(primaryDamageType, directDamage, fireRate, thunderRate, iceRate);
        totalDamage = breakdown.Total;

        elementalEffects = ResolveElementalEffects(
            hit,
            attacker,
            entryController,
            query,
            canCritical,
            critChance,
            criticalMultiplier);

        float lifeStealRate = ResolveAttackerStat(attacker, entryController, query, ActorStatId.LifeStealRate);
        lifeStealAmount = totalDamage * lifeStealRate;
    }

    private static CombatEntryQuery ResolveEntryQuery(
        HitEvent hit,
        CombatController attacker,
        CombatEntryController entryController)
    {
        if (entryController == null)
            return default;

        if (!hit.IsDerivedAttack)
            return entryController.BuildQuery(hit);

        // Derived attacks should resolve from their own AttackData and global attacker stats only.
        // They should not inherit action / phase / card scoped entry effects from the source hit.
        return new CombatEntryQuery(
            attacker,
            skill: null,
            combo: null,
            skillSlot: CombatSkillSlot.None,
            action: null,
            phase: null);
    }

    private static HitDamageBreakdown BuildDamageBreakdown(
        DamageType primaryDamageType,
        float directDamage,
        float fireRate,
        float thunderRate,
        float iceRate)
    {
        float physical = 0f;
        float fire = 0f;
        float thunder = 0f;
        float ice = 0f;

        switch (primaryDamageType)
        {
            case DamageType.Fire:
                fire = directDamage;
                break;

            case DamageType.Thunder:
                thunder = directDamage;
                break;

            case DamageType.Ice:
                ice = directDamage;
                break;

            default:
                physical = directDamage;
                break;
        }

        if (fireRate > 0f)
        {
            if (primaryDamageType == DamageType.Fire)
                fire += directDamage * fireRate;
            else
                fire = directDamage * fireRate;
        }

        if (thunderRate > 0f)
        {
            if (primaryDamageType == DamageType.Thunder)
                thunder += directDamage * thunderRate;
            else
                thunder = directDamage * thunderRate;
        }

        if (iceRate > 0f)
        {
            if (primaryDamageType == DamageType.Ice)
                ice += directDamage * iceRate;
            else
                ice = directDamage * iceRate;
        }

        return new HitDamageBreakdown(physical, fire, thunder, ice);
    }

    private static HitDamageBreakdown ScaleDamageBreakdown(HitDamageBreakdown source, float multiplier)
    {
        float safeMultiplier = Mathf.Max(0f, multiplier);
        return new HitDamageBreakdown(
            source.physical * safeMultiplier,
            source.fire * safeMultiplier,
            source.thunder * safeMultiplier,
            source.ice * safeMultiplier);
    }

    private static ResolvedElementalEffect[] ResolveElementalEffects(
        HitEvent hit,
        CombatController attacker,
        CombatEntryController entryController,
        in CombatEntryQuery query,
        bool canCritical,
        float critChance,
        float criticalMultiplier)
    {
        var resolved = new List<ResolvedElementalEffect>(8);
        CollectAttackElementalEffects(hit, canCritical, critChance, criticalMultiplier, resolved);
        entryController?.CollectResolvedElementalEffects(hit, query, canCritical, critChance, criticalMultiplier, resolved);

        if (resolved.Count == 0)
            return EmptyElementalEffects;

        float burnDamageRate = ResolveAttackerStat(attacker, entryController, query, ActorStatId.BurnDamageRate);
        float burnDurationRate = ResolveAttackerStat(attacker, entryController, query, ActorStatId.BurnDurationRate);
        float shockBuildUpRate = ResolveAttackerStat(attacker, entryController, query, ActorStatId.ShockBuildUpRate);
        float shockTriggerDamageRate = ResolveAttackerStat(attacker, entryController, query, ActorStatId.ShockTriggerDamageRate);
        float frostBuildUpRate = ResolveAttackerStat(attacker, entryController, query, ActorStatId.FrostBuildUpRate);
        float freezeDurationRate = ResolveAttackerStat(attacker, entryController, query, ActorStatId.FreezeDurationRate);
        float frostSlowRate = ResolveAttackerStat(attacker, entryController, query, ActorStatId.FrostSlowRate);

        for (int i = 0; i < resolved.Count; i++)
        {
            resolved[i] = ApplyAttackerElementalStats(
                resolved[i],
                burnDamageRate,
                burnDurationRate,
                shockBuildUpRate,
                shockTriggerDamageRate,
                frostBuildUpRate,
                freezeDurationRate,
                frostSlowRate);
        }

        return resolved.ToArray();
    }

    private static void CollectAttackElementalEffects(
        HitEvent hit,
        bool canCritical,
        float criticalChance,
        float criticalMultiplier,
        List<ResolvedElementalEffect> output)
    {
        if (output == null)
            return;

        ElementalEffectDefinition[] attackEffects = hit.Attack.elementalEffects;
        if (attackEffects == null || attackEffects.Length == 0)
            return;

        int attackerInstanceId = hit.Attacker != null ? hit.Attacker.gameObject.GetInstanceID() : 0;
        int skillId = hit.SourceSkill != null ? hit.SourceSkill.GetInstanceID() : 0;
        int actionId = hit.SourceAction != null ? hit.SourceAction.GetInstanceID() : 0;
        int sourceHash = 0x2F31;

        for (int effectIndex = 0; effectIndex < attackEffects.Length; effectIndex++)
        {
            ElementalEffectDefinition definition = attackEffects[effectIndex];
            if (!definition.HasMeaningfulValue)
                continue;

            int sourceKey = BuildElementalSourceKey(
                attackerInstanceId,
                skillId,
                actionId,
                hit.SourcePhaseIndex,
                sourceHash,
                0,
                0,
                effectIndex,
                definition.elementType);

            output.Add(new ResolvedElementalEffect(
                sourceKey,
                attackerInstanceId,
                canCritical,
                criticalChance,
                criticalMultiplier,
                1f,
                1f,
                definition));
        }
    }

    private static ResolvedElementalEffect ApplyAttackerElementalStats(
        ResolvedElementalEffect effect,
        float burnDamageRate,
        float burnDurationRate,
        float shockBuildUpRate,
        float shockTriggerDamageRate,
        float frostBuildUpRate,
        float freezeDurationRate,
        float frostSlowRate)
    {
        ElementalEffectDefinition definition = effect.Definition;
        float resolvedFreezeDurationRate = 1f;
        float resolvedFrostSlowRate = 1f;

        switch (definition.elementType)
        {
            case ElementType.Fire:
                definition.burnDamagePerTick *= 1f + Mathf.Max(0f, burnDamageRate);
                definition.burnDuration *= Mathf.Max(0.01f, burnDurationRate);
                break;

            case ElementType.Thunder:
                definition.shockBuildUp *= 1f + Mathf.Max(0f, shockBuildUpRate);
                definition.shockTriggerDamage *= 1f + Mathf.Max(0f, shockTriggerDamageRate);
                break;

            case ElementType.Ice:
                definition.frostBuildUp *= 1f + Mathf.Max(0f, frostBuildUpRate);
                resolvedFreezeDurationRate = Mathf.Max(0.01f, freezeDurationRate);
                resolvedFrostSlowRate = Mathf.Max(0f, frostSlowRate);
                break;
        }

        return new ResolvedElementalEffect(
            effect.SourceKey,
            effect.AttackerInstanceId,
            effect.CanCritical,
            effect.CriticalChance,
            effect.CriticalMultiplier,
            resolvedFreezeDurationRate,
            resolvedFrostSlowRate,
            definition);
    }

    private static int BuildElementalSourceKey(
        int attackerInstanceId,
        int skillId,
        int actionId,
        int phaseIndex,
        int sourceHash,
        int entryAssetId,
        int entryIndex,
        int effectIndex,
        ElementType elementType)
    {
        unchecked
        {
            int hash = 17;
            hash = (hash * 31) + attackerInstanceId;
            hash = (hash * 31) + skillId;
            hash = (hash * 31) + actionId;
            hash = (hash * 31) + phaseIndex;
            hash = (hash * 31) + sourceHash;
            hash = (hash * 31) + entryAssetId;
            hash = (hash * 31) + entryIndex;
            hash = (hash * 31) + effectIndex;
            hash = (hash * 31) + (int)elementType;
            return hash;
        }
    }

    private static float ResolveAttackerStat(
        CombatController attacker,
        CombatEntryController entryController,
        CombatEntryQuery query,
        ActorStatId statId)
    {
        if (entryController != null)
            return entryController.GetResolvedStatValue(statId, query);

        PlayerStatController statController = attacker != null && attacker.Context != null && attacker.Context.Player != null
            ? attacker.Context.Player.StatController
            : null;
        if (statController != null)
            return statController.GetValue(statId);

        return ActorStatIdUtility.GetDefaultBaseValue(statId);
    }
}
