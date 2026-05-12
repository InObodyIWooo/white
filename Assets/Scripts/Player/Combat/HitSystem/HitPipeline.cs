using System.Collections.Generic;
using UnityEngine;

public sealed class HitPipeline : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private HitResolver resolver;
    [SerializeField] private MonoBehaviour reactionReceiver;
    [SerializeField] private MonoBehaviour resistanceProvider;

    [Header("Reaction Stage")]
    [SerializeField] private bool enableReactionStage = true;
    [SerializeField] private bool requirePositiveHitstun = true;
    [SerializeField] private bool interruptOnStagger = true;
    [SerializeField, Min(0f)] private float baseStaggerResistance;

    private IHitReactionReceiver _cachedReactionReceiver;
    private IHitStaggerResistanceProvider _cachedResistanceProvider;

    private void Awake()
    {
        if (resolver == null)
            resolver = GetComponent<HitResolver>();
        CacheReactionInterfaces();
    }

    private void OnEnable()
    {
        if (_cachedReactionReceiver == null || _cachedResistanceProvider == null)
            CacheReactionInterfaces();
    }

    public HitPipelineResolveOutput Resolve(HitContext legacyContext, DamageReceiver receiver, IReadOnlyList<IHitProcessor> legacyProcessors)
    {
        CombatController combat = receiver != null ? receiver.OwnerCombat : null;
        HitPipelineContext context = new HitPipelineContext(legacyContext, receiver, combat);

        RunInvincibleStage(context);
        if (context.Consumed)
            return FinalizeOutput(context);

        RunLegacyPreStage(context, legacyProcessors);
        if (context.Consumed)
            return FinalizeOutput(context);

        RunGuardStage(context);
        if (context.Consumed)
            return FinalizeOutput(context);

        RunDamageStage(context);
        if (context.Consumed)
            return FinalizeOutput(context);

        RunReactionStage(context);
        RunPresentationStage(context);
        return FinalizeOutput(context);
    }

    private void RunInvincibleStage(HitPipelineContext context)
    {
        if (context == null || context.Receiver == null)
            return;

        if (!context.Receiver.Invincible)
        {
            context.AddTrace("Invincible", "Pass");
            return;
        }

        context.AddTrace("Invincible", "Consumed");
        context.Consume("Target is invincible");
    }

    private static void RunLegacyPreStage(HitPipelineContext context, IReadOnlyList<IHitProcessor> legacyProcessors)
    {
        if (context == null || context.LegacyContext == null || legacyProcessors == null || legacyProcessors.Count == 0)
            return;

        for (int i = 0; i < legacyProcessors.Count; i++)
        {
            IHitProcessor processor = legacyProcessors[i];
            if (processor == null)
                continue;
            if (processor is Behaviour behaviour && !behaviour.isActiveAndEnabled)
                continue;
            if (processor is GuardResolver && context.TargetCombat != null && context.TargetCombat.UseActionGraph)
                continue;

            if (processor.Process(context.LegacyContext))
            {
                context.AddTrace("LegacyPre", $"Consumed by {processor.GetType().Name}");
                context.Consume($"Legacy processor consumed: {processor.GetType().Name}");
                return;
            }
        }

        context.AddTrace("LegacyPre", "Pass");
    }

    private void RunGuardStage(HitPipelineContext context)
    {
        if (context == null)
            return;

        if (context.TargetCombat == null)
        {
            context.AddTrace("GuardArmor", "No combat owner");
            return;
        }

        context.TargetCombat.NotifyBeforeIncomingHitPipeline(context);
        bool resolved = context.TargetCombat.TryResolveIncomingGuard(context);
        context.TargetCombat.NotifyAfterIncomingGuardStage(context, resolved);

        context.GuardResolved = resolved;
        context.AddTrace("GuardArmor", resolved ? "Resolved" : "No guard");
    }

    private void RunDamageStage(HitPipelineContext context)
    {
        if (context == null || context.LegacyContext == null)
            return;

        HitResult result = resolver != null
            ? resolver.Resolve(context.LegacyContext)
            : HitResolver.ResolveDefault(context.LegacyContext);
        context.Result = result;
        context.AddTrace(
            "Damage",
            $"Damage={result.Damage:F2}, Crit={result.IsCritical}, Type={result.PrimaryDamageType}, Status={result.StatusType}, Impact={result.Impact:F2}, Guard={result.GuardType}");
    }

    private void RunReactionStage(HitPipelineContext context)
    {
        if (context == null)
            return;

        if (!enableReactionStage)
        {
            context.AddTrace("HitReaction", "Disabled");
            return;
        }

        if (_cachedReactionReceiver == null)
            _cachedReactionReceiver = ResolveReactionReceiver(context.TargetCombat);
        if (_cachedResistanceProvider == null)
            _cachedResistanceProvider = ResolveResistanceProvider(context.TargetCombat);

        if (_cachedReactionReceiver == null)
        {
            context.AddTrace("HitReaction", "No receiver");
            return;
        }

        HitResult result = context.Result;
        if (requirePositiveHitstun && result.Hitstun <= 0f)
        {
            context.AddTrace("HitReaction", "Skip (hitstun<=0)");
            return;
        }

        float resistance = Mathf.Max(0f, baseStaggerResistance);
        if (_cachedResistanceProvider != null)
            resistance += Mathf.Max(0f, _cachedResistanceProvider.CurrentStaggerResistance);

        if (result.Impact <= resistance)
        {
            context.AddTrace("HitReaction", $"Skip (impact {result.Impact:F2} <= resistance {resistance:F2})");
            return;
        }

        _cachedReactionReceiver.RequestHitReaction(new HitReactionRequest(result, result.Hitstun, interruptOnStagger));
        context.ReactionApplied = true;
        context.AddTrace("HitReaction", "Applied");
    }

    private static void RunPresentationStage(HitPipelineContext context)
    {
        if (context == null)
            return;

        context.AddTrace("Presentation", $"Hitstop={context.Result.Hitstop:F3}, Shake={context.Result.CameraShakePower:F2}");
    }

    private void CacheReactionInterfaces()
    {
        _cachedReactionReceiver = reactionReceiver as IHitReactionReceiver;
        _cachedResistanceProvider = resistanceProvider as IHitStaggerResistanceProvider;

        if (_cachedReactionReceiver == null)
            _cachedReactionReceiver = FindInterfaceInParents<IHitReactionReceiver>(transform);
        if (_cachedResistanceProvider == null)
            _cachedResistanceProvider = FindInterfaceInParents<IHitStaggerResistanceProvider>(transform);
    }

    private static IHitReactionReceiver ResolveReactionReceiver(CombatController combat)
    {
        if (combat is IHitReactionReceiver receiver)
            return receiver;
        if (combat != null)
            return FindInterfaceInParents<IHitReactionReceiver>(combat.transform);
        return null;
    }

    private static IHitStaggerResistanceProvider ResolveResistanceProvider(CombatController combat)
    {
        if (combat is IHitStaggerResistanceProvider provider)
            return provider;
        if (combat != null)
            return FindInterfaceInParents<IHitStaggerResistanceProvider>(combat.transform);
        return null;
    }

    private static TInterface FindInterfaceInParents<TInterface>(Transform root) where TInterface : class
    {
        if (root == null)
            return null;

        MonoBehaviour[] behaviours = root.GetComponentsInParent<MonoBehaviour>(true);
        for (int i = 0; i < behaviours.Length; i++)
        {
            if (behaviours[i] is TInterface result)
                return result;
        }

        return null;
    }

    private HitPipelineResolveOutput FinalizeOutput(HitPipelineContext context)
    {
        HitPipelineResolveOutput output = new HitPipelineResolveOutput(context);
        context?.TargetCombat?.NotifyAfterIncomingHitPipeline(output, context);
        return output;
    }
}
