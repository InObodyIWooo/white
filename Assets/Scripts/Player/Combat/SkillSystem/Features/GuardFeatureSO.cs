using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Game/Combat/Skill Feature/Guard")]
public sealed class GuardFeatureSO : SkillFeatureSO
{
    [Header("Guard")]
    [SerializeField] private GuardProfileSO guardProfile;
    [SerializeField] private GuardMeterProfileSO guardMeterProfile;
    [SerializeField] private string guardMeterKey = "default";
    [SerializeField] private bool resetGuardMeterOnInitialize;

    [Header("Counter")]
    [SerializeField] private GuardCounterConfig counter;

    [Header("Audio")]
    [SerializeField] private AudioClip[] blockSuccessAudioClips;
    [SerializeField] private AudioClip[] parrySuccessAudioClips;

    [Header("FX")]
    [SerializeField] private HitFxProfileSO guardFxProfile;

    public GuardProfileSO GuardProfile => guardProfile;
    public GuardMeterProfileSO GuardMeterProfile => guardMeterProfile;
    public HitFxProfileSO GuardFxProfile => guardFxProfile;
    public GuardCounterConfig Counter => counter;
    public bool HasGuardProfile => guardProfile != null;
    public bool ResetGuardMeterOnInitialize => resetGuardMeterOnInitialize;

    public override ISkillFeatureRuntime CreateRuntime()
    {
        return new GuardFeatureRuntime(this);
    }

    public string ResolveMeterKey(CombatSkillSO ownerSkill)
    {
        if (!string.IsNullOrWhiteSpace(guardMeterKey))
            return guardMeterKey.Trim();
        if (ownerSkill != null && !string.IsNullOrWhiteSpace(ownerSkill.skillId))
            return ownerSkill.skillId.Trim();
        return "default";
    }

    public AudioClip PickBlockSuccessAudioClip()
    {
        return PickRandomClip(blockSuccessAudioClips);
    }

    public AudioClip PickParrySuccessAudioClip()
    {
        return PickRandomClip(parrySuccessAudioClips);
    }

    public static GuardFeatureSO FindOnSkill(CombatSkillSO skill)
    {
        if (skill == null || skill.features == null)
            return null;

        for (int i = 0; i < skill.features.Length; i++)
        {
            if (skill.features[i] is GuardFeatureSO guardFeature)
                return guardFeature;
        }

        return null;
    }

    private static AudioClip PickRandomClip(AudioClip[] clips)
    {
        if (clips == null || clips.Length == 0)
            return null;

        int validCount = 0;
        for (int i = 0; i < clips.Length; i++)
        {
            if (clips[i] != null)
                validCount++;
        }

        if (validCount == 0)
            return null;

        int pick = RandomManager.RangeInt(0, validCount, RandomStream.Fx);
        for (int i = 0; i < clips.Length; i++)
        {
            AudioClip clip = clips[i];
            if (clip == null)
                continue;

            if (pick == 0)
                return clip;
            pick--;
        }

        return null;
    }
}

[Serializable]
public sealed class GuardCounterConfig
{
    public bool enabled;
    public CombatActionSO action;
    public CombatActionSO shortPressAction;
    public CombatActionSO longPressAction;
    public ActionTransitionSO transition;
    [Min(0f)] public float longPressHoldThreshold = 0.25f;
    [Min(0f)] public float window;

    public CombatActionSO ResolveShortAction()
    {
        if (shortPressAction != null)
            return shortPressAction;
        return action;
    }
}

public sealed class GuardFeatureRuntime : SkillFeatureRuntimeBase
{
    private readonly GuardFeatureSO _feature;
    private GuardMeterBank _guardMeterBank;
    private bool _guardActionActive;

    public GuardFeatureRuntime(GuardFeatureSO feature)
    {
        _feature = feature;
    }

    public override int Priority
    {
        get
        {
            int sourcePriority = base.Priority;
            return sourcePriority + 100;
        }
    }

    public override void Initialize(CombatController owner, CombatContext context, CombatSkillSO skill, CombatSkillSlot slot, GrantedSkillFeatureBinding featureBinding)
    {
        base.Initialize(owner, context, skill, slot, featureBinding);
        _guardActionActive = false;

        if (Owner != null)
            _guardMeterBank = Owner.GetComponentInChildren<GuardMeterBank>(true);

        EnsureGuardMeterInitialized();
    }

    public override void OnActionEnter(ActionNodeSO node, CombatActionSO action, bool isOwnerAction)
    {
        if (!isOwnerAction)
            return;
        if (!MatchesGrantedAction(action))
            return;

        _guardActionActive = action != null && action.actionType == CombatActionType.Block;
        if (!_guardActionActive || Context == null)
            return;

        Context.ActiveGuardSkill = Skill;
        Context.ActiveGuardFeature = _feature;
    }

    public override void OnActionExit(ActionNodeSO node, CombatActionSO action, bool isOwnerAction)
    {
        if (!isOwnerAction)
            return;
        if (!MatchesGrantedAction(action))
            return;

        bool wasGuard = action != null && action.actionType == CombatActionType.Block;
        if (!wasGuard)
            return;

        _guardActionActive = false;
        if (Context == null)
            return;

        if (Context.ActiveGuardSkill == Skill)
            Context.ActiveGuardSkill = null;
        if (Context.ActiveGuardFeature == _feature)
            Context.ActiveGuardFeature = null;
    }

    public override bool TryResolveIncomingGuard(HitPipelineContext pipelineContext)
    {
        if (pipelineContext == null || pipelineContext.LegacyContext == null)
            return false;
        if (!_guardActionActive)
            return false;
        if (_feature == null || _feature.GuardProfile == null)
            return false;
        if (Context == null || Owner == null)
            return false;
        if (Context.ActiveGuardFeature != _feature)
            return false;

        HitContext legacy = pipelineContext.LegacyContext;
        if (legacy.GuardType != GuardResolveType.None)
            return true;

        GuardProfileSO profile = _feature.GuardProfile;
        bool fromFront = IsFromFront(legacy, profile);
        if (!fromFront)
            return false;

        if (Context.ParryWindowOpen && !legacy.Hit.Attack.unparryable)
        {
            if (ApplyGuardDamage(legacy, profile, profile.ParryGuardDamageMultiplier))
                return false;

            legacy.GuardType = GuardResolveType.Parry;
            ApplyMultipliers(legacy, profile.ParryDamageMultiplier, profile.ParryHitstunMultiplier, profile.ParryImpactMultiplier, profile.ParryCameraShakeMultiplier, profile.ParryKnockbackMultiplier, profile.ParryHitstopMultiplier);
            Context.Player?.AnimDriver?.TriggerGuardSuccess();
            Context.Player?.AfterimageEmitter?.PlayGuardSuccessBurst(Context.Player.Facing);
            Owner.Events?.RaiseParrySuccess(new ParryEvent(legacy.Hit));
            ApplyParryCounterHitstun(legacy, profile.ParryCounterHitstun);
            OpenCounterWindowFromConfig();
            return true;
        }

        if (Context.BlockWindowOpen && !legacy.Hit.Attack.unblockable)
        {
            if (ApplyGuardDamage(legacy, profile, profile.BlockGuardDamageMultiplier))
                return false;

            legacy.GuardType = GuardResolveType.Block;
            ApplyMultipliers(legacy, profile.BlockDamageMultiplier, profile.BlockHitstunMultiplier, profile.BlockImpactMultiplier, profile.BlockCameraShakeMultiplier, profile.BlockKnockbackMultiplier, profile.BlockHitstopMultiplier);
            Context.Player?.AnimDriver?.TriggerGuardSuccess();
            Owner.Events?.RaiseBlockSuccess(new BlockEvent(legacy.Hit));
            return true;
        }

        return false;
    }

    public override void Dispose()
    {
        _guardActionActive = false;
    }

    private void EnsureGuardMeterInitialized()
    {
        if (_guardMeterBank == null || Skill == null || _feature == null || _feature.GuardProfile == null)
            return;

        string meterKey = _feature.ResolveMeterKey(Skill);
        _guardMeterBank.EnsureMeter(meterKey, _feature.GuardMeterProfile, _feature.ResetGuardMeterOnInitialize);
    }

    private bool IsFromFront(HitContext context, GuardProfileSO profile)
    {
        if (context == null || !profile.RequireFront)
            return true;
        if (context.Target == null)
            return true;

        int facing = Context != null && Context.Player != null && Context.Player.Facing < 0 ? -1 : 1;
        float sourceX = context.Hit.Attacker != null
            ? context.Hit.Attacker.transform.position.x
            : context.Hit.SourcePosition.x;

        if (context.Hit.Attacker == null && context.Hit.SourcePosition == Vector2.zero)
            return true;

        float attackerDx = sourceX - context.Target.transform.position.x;
        if (Mathf.Abs(attackerDx) <= 0.0001f)
            return true;

        int attackerSide = attackerDx > 0f ? 1 : -1;
        return attackerSide == facing;
    }

    private void OpenCounterWindowFromConfig()
    {
        if (Owner == null || _feature == null)
            return;

        GuardCounterConfig counter = _feature.Counter;
        if (counter == null || !counter.enabled || counter.window <= 0f)
            return;

        CombatActionSO shortAction = counter.ResolveShortAction();
        CombatActionSO longAction = counter.longPressAction;
        ActionTransitionSO transition = counter.transition;
        bool hasShortTarget = shortAction != null || (transition != null && transition.targetNode != null);
        bool hasLongTarget = longAction != null;
        if (!hasShortTarget && !hasLongTarget)
            return;

        Owner.OpenCounterWindow(
            shortAction,
            longAction,
            transition,
            counter.window,
            counter.longPressHoldThreshold);
    }

    private static void ApplyMultipliers(HitContext ctx, float damage, float hitstun, float impact, float cameraShake, float knockback, float hitstop)
    {
        if (ctx == null)
            return;

        ctx.DamageMultiplier *= Mathf.Max(0f, damage);
        ctx.HitstunMultiplier *= Mathf.Max(0f, hitstun);
        ctx.ImpactMultiplier *= Mathf.Max(0f, impact);
        ctx.CameraShakeMultiplier *= Mathf.Max(0f, cameraShake);
        ctx.KnockbackMultiplier *= Mathf.Max(0f, knockback);
        ctx.HitstopMultiplier *= Mathf.Max(0f, hitstop);
    }

    private static void ApplyParryCounterHitstun(HitContext context, float duration)
    {
        if (context == null || duration <= 0f)
            return;

        if (context.Hit.Attacker != null)
        {
            context.Hit.Attacker.RequestHitstun(duration);
            return;
        }

        context.Hit.AttackerStunReceiver?.RequestHitstun(duration);
    }

    private bool ApplyGuardDamage(HitContext context, GuardProfileSO profile, float multiplier)
    {
        if (context == null || profile == null || _guardMeterBank == null || Skill == null || _feature == null)
            return false;

        float baseGuard = context.Hit.Attack.guardDamage > 0f ? context.Hit.Attack.guardDamage : context.Hit.Attack.damage;
        float guardDamage = Mathf.Max(0f, baseGuard * multiplier);
        if (guardDamage <= 0f)
            return false;

        string meterKey = _feature.ResolveMeterKey(Skill);
        bool broken = _guardMeterBank.Consume(meterKey, _feature.GuardMeterProfile, guardDamage, out _);
        if (!broken)
            return false;

        Owner.CancelAction();
        if (profile.GuardBreakHitstun > 0f)
            Owner.RequestHitstun(profile.GuardBreakHitstun);
        return true;
    }
}
