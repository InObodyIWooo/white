using UnityEngine;

public enum GuardResolveType
{
    None,
    Block,
    Parry
}

public sealed class GuardResolver : HitProcessorBase
{
    [SerializeField] private GuardMeterBank guardMeterBank;
    [SerializeField] private CombatController ownerCombat;

    private void Awake()
    {
        if (ownerCombat == null)
            ownerCombat = GetComponentInParent<CombatController>();
        if (guardMeterBank == null)
            guardMeterBank = GetComponentInParent<GuardMeterBank>();
    }

    public override bool Process(HitContext ctx)
    {
        if (ctx == null)
            return false;


        CombatController combat = ownerCombat != null ? ownerCombat : ctx.Receiver?.OwnerCombat;
        if (combat == null || combat.Context == null)
            return false;

        CombatContext combatCtx = combat.Context;
        CombatSkillSO guardSkill = combatCtx.ActiveGuardSkill;
        GuardFeatureSO guardFeature = combatCtx.ActiveGuardFeature;
        GuardProfileSO profile = guardFeature != null ? guardFeature.GuardProfile : null;
        if (profile == null)
            return false;

        bool fromFront = IsFromFront(ctx, combatCtx, profile);

        if (ctx.GuardType == GuardResolveType.None && combatCtx.ParryWindowOpen && !ctx.Hit.Attack.unparryable && fromFront)
        {
            if (ApplyGuardDamage(ctx, profile, guardSkill, guardFeature, profile.ParryGuardDamageMultiplier))
                return false;

            ctx.GuardType = GuardResolveType.Parry;

            Debug.Log($"[Guard] parry success target={ctx.Target?.name} atk={ctx.Hit.Attacker?.name ?? "None"}");
            ApplyMultipliers(
                ctx,
                profile.ParryDamageMultiplier,
                profile.ParryHitstunMultiplier,
                profile.ParryImpactMultiplier,
                profile.ParryCameraShakeMultiplier,
                profile.ParryKnockbackMultiplier,
                profile.ParryHitstopMultiplier);
            PlayerContext player = combatCtx.Player;
            player?.AnimDriver?.TriggerGuardSuccess();
            player?.AfterimageEmitter?.PlayGuardSuccessBurst(player.Facing);
            combat.Events?.RaiseParrySuccess(new ParryEvent(ctx.Hit));
            ApplyParryCounterHitstun(ctx, profile.ParryCounterHitstun);

            GuardCounterConfig counter = guardFeature != null ? guardFeature.Counter : null;
            if (counter != null && counter.enabled && counter.window > 0f)
            {
                CombatActionSO shortAction = counter.ResolveShortAction();
                CombatActionSO longAction = counter.longPressAction;
                ActionTransitionSO transition = counter.transition;
                bool hasShortTarget = shortAction != null || (transition != null && transition.targetNode != null);
                bool hasLongTarget = longAction != null;
                if (hasShortTarget || hasLongTarget)
                {
                    combat.OpenCounterWindow(
                        shortAction,
                        longAction,
                        transition,
                        counter.window,
                        counter.longPressHoldThreshold);
                }
            }
            return false;
        }

        if (ctx.GuardType == GuardResolveType.None && combatCtx.BlockWindowOpen && !ctx.Hit.Attack.unblockable && fromFront)
        {
            if (ApplyGuardDamage(ctx, profile, guardSkill, guardFeature, profile.BlockGuardDamageMultiplier))
                return false;

            ctx.GuardType = GuardResolveType.Block;

            Debug.Log($"[Guard] block success target={ctx.Target?.name} atk={ctx.Hit.Attacker?.name ?? "None"}");
            ApplyMultipliers(
                ctx,
                profile.BlockDamageMultiplier,
                profile.BlockHitstunMultiplier,
                profile.BlockImpactMultiplier,
                profile.BlockCameraShakeMultiplier,
                profile.BlockKnockbackMultiplier,
                profile.BlockHitstopMultiplier);
            PlayerContext player = combatCtx.Player;
            player?.AnimDriver?.TriggerGuardSuccess();
            combat.Events?.RaiseBlockSuccess(new BlockEvent(ctx.Hit));
            return false;
        }

        return false;
    }

    private bool IsFromFront(HitContext ctx, CombatContext combatCtx, GuardProfileSO profile)
    {
        if (!profile.RequireFront) return true;
        if (ctx.Target == null) return true;

        int facing = combatCtx.Player != null ? (combatCtx.Player.Facing >= 0 ? 1 : -1) : 1;
        float sourceX = ctx.Hit.Attacker != null
            ? ctx.Hit.Attacker.transform.position.x
            : ctx.Hit.SourcePosition.x;

        if (ctx.Hit.Attacker == null && ctx.Hit.SourcePosition == Vector2.zero)
            return true;

        float attackerDx = sourceX - ctx.Target.transform.position.x;
        if (Mathf.Abs(attackerDx) <= 0.0001f) return true;
        int attackerSide = attackerDx > 0f ? 1 : -1;
        return attackerSide == facing;
    }

    private static void ApplyMultipliers(HitContext ctx, float damage, float hitstun, float impact, float cameraShake, float knockback, float hitstop)
    {
        ctx.DamageMultiplier *= Mathf.Max(0f, damage);
        ctx.HitstunMultiplier *= Mathf.Max(0f, hitstun);
        ctx.ImpactMultiplier *= Mathf.Max(0f, impact);
        ctx.CameraShakeMultiplier *= Mathf.Max(0f, cameraShake);
        ctx.KnockbackMultiplier *= Mathf.Max(0f, knockback);
        ctx.HitstopMultiplier *= Mathf.Max(0f, hitstop);
    }

    private static void ApplyParryCounterHitstun(HitContext ctx, float duration)
    {
        if (duration <= 0f || ctx == null)
            return;

        if (ctx.Hit.Attacker != null)
        {
            ctx.Hit.Attacker.RequestHitstun(duration);
            return;
        }

        ctx.Hit.AttackerStunReceiver?.RequestHitstun(duration);
    }

    private bool ApplyGuardDamage(HitContext ctx, GuardProfileSO profile, CombatSkillSO guardSkill, GuardFeatureSO guardFeature, float multiplier)
    {
        if (guardMeterBank == null || guardSkill == null || guardFeature == null || profile == null)
            return false;

        float baseGuard = ctx.Hit.Attack.guardDamage > 0f ? ctx.Hit.Attack.guardDamage : ctx.Hit.Attack.damage;
        float guardDamage = Mathf.Max(0f, baseGuard * multiplier);
        if (guardDamage <= 0f)
            return false;

        string meterKey = guardFeature.ResolveMeterKey(guardSkill);
        bool broken = guardMeterBank.Consume(meterKey, guardFeature.GuardMeterProfile, guardDamage, out _);

        if (!broken)
            return false;

        CombatController combat = ownerCombat != null ? ownerCombat : ctx.Receiver?.OwnerCombat;
        if (combat == null)
            return true;

        combat.CancelAction();
        if (profile.GuardBreakHitstun > 0f)
            combat.RequestHitstun(profile.GuardBreakHitstun);
        return true;
    }
}
