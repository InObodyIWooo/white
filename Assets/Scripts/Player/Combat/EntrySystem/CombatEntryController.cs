using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class CombatEntryController : MonoBehaviour
{
    private const string AggregatedStatSourceId = "combat_entries";
    private const string AggregatedTraitSourceId = "combat_entries";

    [SerializeField] private PlayerController playerController;
    [SerializeField] private PlayerStatController statController;
    [SerializeField] private CombatController combatController;
    [SerializeField] private CombatTraitSystem traitSystem;
    [SerializeField] private int runtimeEntryCount;
    [SerializeField] private int runtimeBoundEntryCount;
    [SerializeField] private int runtimeGlobalModifierCount;
    [SerializeField] private int runtimeGlobalTraitCount;

    public event Action EntriesChanged;

    public int EntryCount => _activeEntries.Count + _activeBoundEntries.Count;

    private readonly Dictionary<string, List<CombatEntrySO>> _entrySources = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<CombatBoundEntry>> _boundEntrySources = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<ActorStatModifierDefinition>> _legacyGlobalStatSources = new(StringComparer.Ordinal);
    private readonly List<CombatEntrySO> _activeEntries = new();
    private readonly List<CombatBoundEntry> _activeBoundEntries = new();
    private readonly List<ActorStatModifier> _globalStatModifiers = new();
    private readonly List<CombatTraitSO> _globalTraits = new();

    public void Initialize(
        PlayerController owner,
        PlayerStatController stats,
        CombatController combat,
        CombatTraitSystem traits = null)
    {
        if (owner != null)
            playerController = owner;
        if (stats != null)
            statController = stats;
        if (combat != null)
            combatController = combat;
        if (traits != null)
            traitSystem = traits;

        ResolveReferences();
        RebuildCaches(notify: false);
    }

    public void SetEntrySource(string sourceId, IReadOnlyList<CombatEntrySO> entries)
    {
        string normalizedSourceId = CombatEntryScopeUtility.NormalizeId(sourceId);
        if (string.IsNullOrEmpty(normalizedSourceId))
            return;

        if (entries == null || entries.Count == 0)
        {
            RemoveSource(normalizedSourceId);
            return;
        }

        var copy = new List<CombatEntrySO>(entries.Count);
        for (int i = 0; i < entries.Count; i++)
        {
            CombatEntrySO entry = entries[i];
            if (entry != null)
                copy.Add(entry);
        }

        if (copy.Count == 0)
        {
            RemoveSource(normalizedSourceId);
            return;
        }

        _entrySources[normalizedSourceId] = copy;
        RebuildCaches(notify: true);
    }

    public void SetGlobalStatSource(string sourceId, IReadOnlyList<ActorStatModifierDefinition> modifiers)
    {
        string normalizedSourceId = CombatEntryScopeUtility.NormalizeId(sourceId);
        if (string.IsNullOrEmpty(normalizedSourceId))
            return;

        if (modifiers == null || modifiers.Count == 0)
        {
            RemoveSource(normalizedSourceId);
            return;
        }

        var copy = new List<ActorStatModifierDefinition>(modifiers.Count);
        for (int i = 0; i < modifiers.Count; i++)
            copy.Add(modifiers[i]);

        _legacyGlobalStatSources[normalizedSourceId] = copy;
        RebuildCaches(notify: true);
    }

    public void SetBoundEntrySource(string sourceId, IReadOnlyList<CombatBoundEntry> entries)
    {
        string normalizedSourceId = CombatEntryScopeUtility.NormalizeId(sourceId);
        if (string.IsNullOrEmpty(normalizedSourceId))
            return;

        if (entries == null || entries.Count == 0)
        {
            RemoveSource(normalizedSourceId);
            return;
        }

        var copy = new List<CombatBoundEntry>(entries.Count);
        for (int i = 0; i < entries.Count; i++)
        {
            CombatBoundEntry entry = entries[i];
            if (entry.IsValid)
                copy.Add(entry);
        }

        if (copy.Count == 0)
        {
            RemoveSource(normalizedSourceId);
            return;
        }

        _boundEntrySources[normalizedSourceId] = copy;
        RebuildCaches(notify: true);
    }

    public void RemoveSource(string sourceId)
    {
        string normalizedSourceId = CombatEntryScopeUtility.NormalizeId(sourceId);
        if (string.IsNullOrEmpty(normalizedSourceId))
            return;

        bool removedEntrySource = _entrySources.Remove(normalizedSourceId);
        bool removedBoundSource = _boundEntrySources.Remove(normalizedSourceId);
        bool removedStatSource = _legacyGlobalStatSources.Remove(normalizedSourceId);
        if (removedEntrySource || removedBoundSource || removedStatSource)
            RebuildCaches(notify: true);
    }

    public CombatEntryQuery BuildQuery(
        CombatController combat = null,
        CombatSkillSO skillOverride = null,
        CombatActionSO actionOverride = null,
        CombatActionPhase phaseOverride = null)
    {
        CombatController resolvedCombat = combat != null ? combat : combatController;
        CombatSkillSO skill = skillOverride;
        CombatActionSO action = actionOverride;
        CombatActionPhase phase = phaseOverride;
        CombatComboSO combo = resolvedCombat != null ? resolvedCombat.CurrentComboData : null;

        if (resolvedCombat != null)
        {
            CombatContext context = resolvedCombat.Context;
            if (skill == null)
                skill = context != null ? context.ActiveSkill : null;
            if (action == null)
                action = resolvedCombat.CurrentActionData;
            if (phase == null)
                phase = resolvedCombat.CurrentActionPhase;
        }

        CombatSkillSlot slot = ResolveSkillSlot(resolvedCombat, skill);
        return new CombatEntryQuery(resolvedCombat, skill, combo, slot, action, phase);
    }

    public CombatEntryQuery BuildQuery(HitEvent hit)
    {
        CombatController combat = hit.Attacker;
        CombatSkillSO skill = hit.SourceSkill;
        CombatActionSO action = hit.SourceAction;
        CombatActionPhase phase = null;
        CombatComboSO combo = combat != null ? combat.CurrentComboData : null;

        if (action != null && action.IsValidPhaseIndex(hit.SourcePhaseIndex))
            phase = action.GetPhase(hit.SourcePhaseIndex);

        CombatSkillSlot slot = hit.SourceSkillSlot;
        if (skill == null && combat != null)
            skill = combat.Context != null ? combat.Context.ActiveSkill : null;
        if (action == null && combat != null)
            action = combat.CurrentActionData;
        if (phase == null && combat != null)
            phase = combat.CurrentActionPhase;
        if (slot == CombatSkillSlot.None)
            slot = ResolveSkillSlot(combat, skill);

        return new CombatEntryQuery(combat, skill, combo, slot, action, phase);
    }

    public float GetResolvedStatValue(ActorStatId statId, in CombatEntryQuery query)
    {
        float baseValue = statController != null
            ? statController.GetValue(statId)
            : ActorStatIdUtility.GetDefaultBaseValue(statId);

        float addFlat = 0f;
        float addPercentBase = 0f;
        float multiplier = 1f;
        float overrideValue = 0f;
        bool hasOverride = false;

        AccumulateIntrinsicModifiers(query.Action != null ? query.Action.baseEntries : null, ref addFlat, ref addPercentBase, ref multiplier, ref overrideValue, ref hasOverride, statId);
        AccumulateIntrinsicModifiers(query.Phase != null ? query.Phase.baseEntries : null, ref addFlat, ref addPercentBase, ref multiplier, ref overrideValue, ref hasOverride, statId);

        for (int i = 0; i < _activeEntries.Count; i++)
        {
            CombatEntrySO entry = _activeEntries[i];
            if (entry == null ||
                entry.scope.kind == CombatEntryScopeKind.PlayerGlobal ||
                !CombatEntryScopeUtility.Matches(entry.scope, query) ||
                entry.statModifiers == null)
            {
                continue;
            }

            for (int modifierIndex = 0; modifierIndex < entry.statModifiers.Length; modifierIndex++)
            {
                ActorStatModifierDefinition modifier = entry.statModifiers[modifierIndex];
                if (modifier.statId != statId)
                    continue;

                switch (modifier.operation)
                {
                    case ActorStatModifierOperation.AddFlat:
                        addFlat += modifier.value;
                        break;

                    case ActorStatModifierOperation.AddPercentBase:
                        addPercentBase += modifier.value;
                        break;

                    case ActorStatModifierOperation.Multiply:
                        multiplier *= modifier.value;
                        break;

                    case ActorStatModifierOperation.Override:
                        overrideValue = modifier.value;
                        hasOverride = true;
                        break;
                }
            }
        }

        for (int i = 0; i < _activeBoundEntries.Count; i++)
        {
            CombatBoundEntry boundEntry = _activeBoundEntries[i];
            if (!boundEntry.Matches(query))
                continue;

            AccumulateIntrinsicModifiers(boundEntry.entry != null ? boundEntry.entry.statModifiers : null, ref addFlat, ref addPercentBase, ref multiplier, ref overrideValue, ref hasOverride, statId);
        }

        float resolved = (baseValue + addFlat + (baseValue * addPercentBase)) * multiplier;
        if (hasOverride)
            resolved = overrideValue;

        return ActorStatIdUtility.ClampValue(statId, resolved);
    }

    public void CollectGrantedSkillFeatureBindings(
        CombatSkillSO skill,
        CombatSkillSlot slot,
        List<GrantedSkillFeatureBinding> output)
    {
        if (output == null)
            return;

        output.Clear();
        CollectIntrinsicGrantedSkillFeatureBindings(skill, output);
        AppendReferencedGrantedFeatureBindings(skill != null ? skill.features : null, output);

        CombatEntryQuery query = new CombatEntryQuery(combatController, skill, combo: null, slot, action: null, phase: null);
        for (int i = 0; i < _activeEntries.Count; i++)
        {
            CombatEntrySO entry = _activeEntries[i];
            if (entry == null || !CombatEntryScopeUtility.Matches(entry.scope, query))
                continue;

            AppendGrantedSkillFeatureBindings(entry, action: null, phaseIndex: -1, output);
            AppendReferencedGrantedFeatureBindings(entry.grantedSkillFeatures, output);
        }

        for (int i = 0; i < _activeBoundEntries.Count; i++)
        {
            CombatBoundEntry boundEntry = _activeBoundEntries[i];
            if (!IsBoundEntryRelevantToSkill(boundEntry, skill))
                continue;

            AppendGrantedSkillFeatureBindings(
                boundEntry.entry,
                boundEntry.action,
                boundEntry.phaseIndex,
                output);
            AppendReferencedGrantedFeatureBindings(boundEntry.entry != null ? boundEntry.entry.grantedSkillFeatures : null, output);
        }
    }

    public void CollectGrantedComboFeatureBindings(
        CombatComboSO combo,
        List<GrantedSkillFeatureBinding> output)
    {
        if (output == null)
            return;

        output.Clear();
        CollectIntrinsicGrantedSkillFeatureBindings(combo, output);

        CombatEntryQuery query = new CombatEntryQuery(combatController, skill: null, combo, CombatSkillSlot.None, action: null, phase: null);
        for (int i = 0; i < _activeEntries.Count; i++)
        {
            CombatEntrySO entry = _activeEntries[i];
            if (entry == null || !CombatEntryScopeUtility.Matches(entry.scope, query))
                continue;

            AppendGrantedSkillFeatureBindings(entry, action: null, phaseIndex: -1, output);
        }

        for (int i = 0; i < _activeBoundEntries.Count; i++)
        {
            CombatBoundEntry boundEntry = _activeBoundEntries[i];
            if (!IsBoundEntryRelevantToCombo(boundEntry, combo))
                continue;

            AppendGrantedSkillFeatureBindings(
                boundEntry.entry,
                boundEntry.action,
                boundEntry.phaseIndex,
                output);
        }
    }

    public void AppendIntrinsicGrantedActionGraphFeatureBindings(
        ActionNodeSO root,
        List<GrantedSkillFeatureBinding> output)
    {
        if (root == null || output == null)
            return;

        List<CombatBoundEntry> bindings = new List<CombatBoundEntry>();
        HashSet<int> bindingKeys = new HashSet<int>();
        CollectIntrinsicGraphBaseEntryBindings(
            root,
            bindings,
            bindingKeys,
            new HashSet<ActionNodeSO>(),
            new HashSet<CombatComboSO>());

        for (int i = 0; i < bindings.Count; i++)
        {
            CombatBoundEntry binding = bindings[i];
            if (!binding.IsValid)
                continue;

            AppendGrantedSkillFeatureBindings(
                binding.entry,
                binding.action,
                binding.phaseIndex,
                output);
        }
    }

    public void AppendActiveBoundGrantedFeatureBindings(List<GrantedSkillFeatureBinding> output)
    {
        if (output == null)
            return;

        for (int i = 0; i < _activeBoundEntries.Count; i++)
        {
            CombatBoundEntry boundEntry = _activeBoundEntries[i];
            if (!boundEntry.IsValid)
                continue;

            AppendGrantedSkillFeatureBindings(
                boundEntry.entry,
                boundEntry.action,
                boundEntry.phaseIndex,
                output);
        }
    }

    public void CollectGrantedSkillFeatures(
        CombatSkillSO skill,
        CombatSkillSlot slot,
        List<SkillFeatureSO> output)
    {
        if (output == null)
            return;

        output.Clear();
        AppendIntrinsicGrantedSkillFeatures(skill, output);

        CombatEntryQuery query = new CombatEntryQuery(combatController, skill, combo: null, slot, action: null, phase: null);
        for (int i = 0; i < _activeEntries.Count; i++)
        {
            CombatEntrySO entry = _activeEntries[i];
            if (entry == null ||
                entry.grantedSkillFeatures == null ||
                entry.grantedSkillFeatures.Length == 0 ||
                !CombatEntryScopeUtility.Matches(entry.scope, query))
            {
                continue;
            }

            for (int featureIndex = 0; featureIndex < entry.grantedSkillFeatures.Length; featureIndex++)
            {
                SkillFeatureSO feature = entry.grantedSkillFeatures[featureIndex];
                if (feature != null)
                    output.Add(feature);
            }
        }

        for (int i = 0; i < _activeBoundEntries.Count; i++)
        {
            CombatBoundEntry boundEntry = _activeBoundEntries[i];
            if (!IsBoundEntryRelevantToSkill(boundEntry, skill) ||
                boundEntry.entry == null ||
                boundEntry.entry.grantedSkillFeatures == null ||
                boundEntry.entry.grantedSkillFeatures.Length == 0)
            {
                continue;
            }

            for (int featureIndex = 0; featureIndex < boundEntry.entry.grantedSkillFeatures.Length; featureIndex++)
            {
                SkillFeatureSO feature = boundEntry.entry.grantedSkillFeatures[featureIndex];
                if (feature != null)
                    output.Add(feature);
            }
        }
    }

    public bool TryFindGrantedFeature<TFeature>(
        CombatSkillSO skill,
        CombatSkillSlot slot,
        out TFeature feature)
        where TFeature : SkillFeatureSO
    {
        if (TryFindIntrinsicGrantedFeature(skill, out feature))
            return true;

        CombatEntryQuery query = new CombatEntryQuery(combatController, skill, combo: null, slot, action: null, phase: null);
        for (int i = 0; i < _activeEntries.Count; i++)
        {
            CombatEntrySO entry = _activeEntries[i];
            if (entry == null ||
                entry.grantedSkillFeatures == null ||
                !CombatEntryScopeUtility.Matches(entry.scope, query))
            {
                continue;
            }

            for (int featureIndex = 0; featureIndex < entry.grantedSkillFeatures.Length; featureIndex++)
            {
                if (entry.grantedSkillFeatures[featureIndex] is TFeature typedFeature)
                {
                    feature = typedFeature;
                    return true;
                }
            }
        }

        for (int i = 0; i < _activeBoundEntries.Count; i++)
        {
            CombatBoundEntry boundEntry = _activeBoundEntries[i];
            if (!IsBoundEntryRelevantToSkill(boundEntry, skill) ||
                boundEntry.entry == null ||
                boundEntry.entry.grantedSkillFeatures == null)
            {
                continue;
            }

            for (int featureIndex = 0; featureIndex < boundEntry.entry.grantedSkillFeatures.Length; featureIndex++)
            {
                if (boundEntry.entry.grantedSkillFeatures[featureIndex] is TFeature typedFeature)
                {
                    feature = typedFeature;
                    return true;
                }
            }
        }

        feature = null;
        return false;
    }

    public void CollectResolvedElementalEffects(
        HitEvent hit,
        in CombatEntryQuery query,
        bool canCritical,
        float criticalChance,
        float criticalMultiplier,
        List<ResolvedElementalEffect> output)
    {
        if (output == null)
            return;

        int attackerInstanceId = hit.Attacker != null ? hit.Attacker.gameObject.GetInstanceID() : 0;

        CollectIntrinsicElementalEffects(
            query.Action != null ? query.Action.baseEntries : null,
            query,
            attackerInstanceId,
            canCritical,
            criticalChance,
            criticalMultiplier,
            output,
            "action_base");

        CollectIntrinsicElementalEffects(
            query.Phase != null ? query.Phase.baseEntries : null,
            query,
            attackerInstanceId,
            canCritical,
            criticalChance,
            criticalMultiplier,
            output,
            "phase_base");

        foreach (KeyValuePair<string, List<CombatEntrySO>> source in _entrySources)
        {
            List<CombatEntrySO> entries = source.Value;
            if (entries == null)
                continue;

            for (int i = 0; i < entries.Count; i++)
            {
                CombatEntrySO entry = entries[i];
                if (entry == null || !CombatEntryScopeUtility.Matches(entry.scope, query))
                    continue;

                AppendEntryElementalEffects(
                    entry,
                    query,
                    attackerInstanceId,
                    canCritical,
                    criticalChance,
                    criticalMultiplier,
                    output,
                    source.Key,
                    i);
            }
        }

        foreach (KeyValuePair<string, List<CombatBoundEntry>> source in _boundEntrySources)
        {
            List<CombatBoundEntry> entries = source.Value;
            if (entries == null)
                continue;

            for (int i = 0; i < entries.Count; i++)
            {
                CombatBoundEntry boundEntry = entries[i];
                if (!boundEntry.Matches(query))
                    continue;

                AppendEntryElementalEffects(
                    boundEntry.entry,
                    query,
                    attackerInstanceId,
                    canCritical,
                    criticalChance,
                    criticalMultiplier,
                    output,
                    source.Key,
                    i,
                    boundEntry.phaseIndex);
            }
        }
    }

    private void ResolveReferences()
    {
        if (playerController == null)
            playerController = GetComponentInParent<PlayerController>();
        if (combatController == null)
            combatController = GetComponentInParent<CombatController>();
        if (statController == null)
            statController = GetComponentInParent<PlayerStatController>();
        if (traitSystem == null)
            traitSystem = GetComponentInParent<CombatTraitSystem>();
    }

    private void RebuildCaches(bool notify)
    {
        ResolveReferences();
        _activeEntries.Clear();
        _activeBoundEntries.Clear();
        _globalStatModifiers.Clear();
        _globalTraits.Clear();

        foreach (KeyValuePair<string, List<CombatEntrySO>> source in _entrySources)
        {
            List<CombatEntrySO> entries = source.Value;
            if (entries == null)
                continue;

            for (int i = 0; i < entries.Count; i++)
            {
                CombatEntrySO entry = entries[i];
                if (entry != null)
                    _activeEntries.Add(entry);
            }
        }

        foreach (KeyValuePair<string, List<ActorStatModifierDefinition>> source in _legacyGlobalStatSources)
        {
            List<ActorStatModifierDefinition> modifiers = source.Value;
            if (modifiers == null)
                continue;

            for (int i = 0; i < modifiers.Count; i++)
            {
                ActorStatModifierDefinition modifier = modifiers[i];
                _globalStatModifiers.Add(new ActorStatModifier(modifier.statId, modifier.operation, modifier.value));
            }
        }

        foreach (KeyValuePair<string, List<CombatBoundEntry>> source in _boundEntrySources)
        {
            List<CombatBoundEntry> entries = source.Value;
            if (entries == null)
                continue;

            for (int i = 0; i < entries.Count; i++)
            {
                CombatBoundEntry entry = entries[i];
                if (entry.IsValid)
                    _activeBoundEntries.Add(entry);
            }
        }

        for (int i = 0; i < _activeEntries.Count; i++)
        {
            CombatEntrySO entry = _activeEntries[i];
            if (entry == null || entry.scope.kind != CombatEntryScopeKind.PlayerGlobal)
                continue;

            if (entry.statModifiers != null)
            {
                for (int modifierIndex = 0; modifierIndex < entry.statModifiers.Length; modifierIndex++)
                {
                    ActorStatModifierDefinition modifier = entry.statModifiers[modifierIndex];
                    _globalStatModifiers.Add(new ActorStatModifier(modifier.statId, modifier.operation, modifier.value));
                }
            }

            if (entry.grantedTraits != null)
            {
                for (int traitIndex = 0; traitIndex < entry.grantedTraits.Length; traitIndex++)
                {
                    CombatTraitSO trait = entry.grantedTraits[traitIndex];
                    if (trait != null)
                        _globalTraits.Add(trait);
                }
            }
        }

        runtimeEntryCount = _activeEntries.Count;
        runtimeBoundEntryCount = _activeBoundEntries.Count;
        runtimeGlobalModifierCount = _globalStatModifiers.Count;
        runtimeGlobalTraitCount = _globalTraits.Count;

        PublishGlobals();
        if (notify)
            EntriesChanged?.Invoke();
    }

    private void PublishGlobals()
    {
        if (statController != null)
        {
            if (_globalStatModifiers.Count == 0)
                statController.RemoveModifierSource(AggregatedStatSourceId);
            else
                statController.SetActorModifierSource(AggregatedStatSourceId, _globalStatModifiers);
        }

        if (traitSystem != null)
        {
            if (_globalTraits.Count == 0)
                traitSystem.RemoveRuntimeTraitSource(AggregatedTraitSourceId);
            else
                traitSystem.SetRuntimeTraitSource(AggregatedTraitSourceId, _globalTraits);
        }

        if (combatController != null && combatController.Context != null)
            combatController.RefreshEntryRuntimeBindings();
    }

    private static CombatSkillSlot ResolveSkillSlot(CombatController combat, CombatSkillSO skill)
    {
        if (combat == null || skill == null)
            return CombatSkillSlot.None;
        if (skill == combat.Skill1)
            return CombatSkillSlot.Slot1;
        if (skill == combat.Skill2)
            return CombatSkillSlot.Slot2;
        return CombatSkillSlot.None;
    }

    private static void AccumulateIntrinsicModifiers(
        CombatEntrySO[] entries,
        ref float addFlat,
        ref float addPercentBase,
        ref float multiplier,
        ref float overrideValue,
        ref bool hasOverride,
        ActorStatId statId)
    {
        if (entries == null || entries.Length == 0)
            return;

        for (int i = 0; i < entries.Length; i++)
        {
            CombatEntrySO entry = entries[i];
            if (entry == null || entry.statModifiers == null || entry.statModifiers.Length == 0)
                continue;

            AccumulateIntrinsicModifiers(entry.statModifiers, ref addFlat, ref addPercentBase, ref multiplier, ref overrideValue, ref hasOverride, statId);
        }
    }

    private static void AccumulateIntrinsicModifiers(
        ActorStatModifierDefinition[] modifiers,
        ref float addFlat,
        ref float addPercentBase,
        ref float multiplier,
        ref float overrideValue,
        ref bool hasOverride,
        ActorStatId statId)
    {
        if (modifiers == null || modifiers.Length == 0)
            return;

        for (int modifierIndex = 0; modifierIndex < modifiers.Length; modifierIndex++)
        {
            ActorStatModifierDefinition modifier = modifiers[modifierIndex];
            if (modifier.statId != statId)
                continue;

            switch (modifier.operation)
            {
                case ActorStatModifierOperation.AddFlat:
                    addFlat += modifier.value;
                    break;

                case ActorStatModifierOperation.AddPercentBase:
                    addPercentBase += modifier.value;
                    break;

                case ActorStatModifierOperation.Multiply:
                    multiplier *= modifier.value;
                    break;

                case ActorStatModifierOperation.Override:
                    overrideValue = modifier.value;
                    hasOverride = true;
                    break;
            }
        }
    }

    private static void CollectIntrinsicElementalEffects(
        CombatEntrySO[] entries,
        in CombatEntryQuery query,
        int attackerInstanceId,
        bool canCritical,
        float criticalChance,
        float criticalMultiplier,
        List<ResolvedElementalEffect> output,
        string sourcePrefix)
    {
        if (entries == null || entries.Length == 0 || output == null)
            return;

        for (int i = 0; i < entries.Length; i++)
        {
            AppendEntryElementalEffects(
                entries[i],
                query,
                attackerInstanceId,
                canCritical,
                criticalChance,
                criticalMultiplier,
                output,
                sourcePrefix,
                i);
        }
    }

    private static void AppendEntryElementalEffects(
        CombatEntrySO entry,
        in CombatEntryQuery query,
        int attackerInstanceId,
        bool canCritical,
        float criticalChance,
        float criticalMultiplier,
        List<ResolvedElementalEffect> output,
        string sourceId,
        int entryIndex,
        int phaseIndexOverride = -1)
    {
        if (entry == null || output == null || entry.elementalEffects == null || entry.elementalEffects.Length == 0)
            return;

        int actionId = query.Action != null ? query.Action.GetInstanceID() : 0;
        int skillId = query.Skill != null ? query.Skill.GetInstanceID() : 0;
        int phaseIndex = phaseIndexOverride >= 0
            ? phaseIndexOverride
            : ResolvePhaseIndex(query);
        int sourceHash = ComputeStableStringHash(sourceId);

        for (int effectIndex = 0; effectIndex < entry.elementalEffects.Length; effectIndex++)
        {
            ElementalEffectDefinition definition = entry.elementalEffects[effectIndex];
            if (!definition.HasMeaningfulValue)
                continue;

            int sourceKey = BuildElementalSourceKey(
                attackerInstanceId,
                skillId,
                actionId,
                phaseIndex,
                sourceHash,
                entry != null ? entry.GetInstanceID() : 0,
                entryIndex,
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

    private static int ResolvePhaseIndex(in CombatEntryQuery query)
    {
        if (query.Action == null || query.Phase == null || query.Action.phases == null)
            return -1;

        CombatActionPhase[] phases = query.Action.phases;
        for (int i = 0; i < phases.Length; i++)
        {
            if (ReferenceEquals(phases[i], query.Phase))
                return i;
        }

        return -1;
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

    private static int ComputeStableStringHash(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return 0;

        unchecked
        {
            int hash = 23;
            for (int i = 0; i < value.Length; i++)
            hash = (hash * 31) + value[i];
            return hash;
        }
    }

    private static void AppendGrantedSkillFeatureBindings(
        CombatEntrySO entry,
        CombatActionSO action,
        int phaseIndex,
        List<GrantedSkillFeatureBinding> output)
    {
        if (entry == null ||
            output == null ||
            entry.grantedSkillFeatures == null ||
            entry.grantedSkillFeatures.Length == 0)
        {
            return;
        }

        for (int featureIndex = 0; featureIndex < entry.grantedSkillFeatures.Length; featureIndex++)
        {
            SkillFeatureSO feature = entry.grantedSkillFeatures[featureIndex];
            if (feature == null)
                continue;

            output.Add(new GrantedSkillFeatureBinding(feature, entry, action, phaseIndex));
        }
    }

    private static void AppendReferencedGrantedFeatureBindings(
        SkillFeatureSO[] features,
        List<GrantedSkillFeatureBinding> output)
    {
        if (features == null || features.Length == 0 || output == null)
            return;

        List<CombatBoundEntry> bindings = new List<CombatBoundEntry>();
        HashSet<int> bindingKeys = new HashSet<int>();
        HashSet<ActionNodeSO> visitedNodes = new HashSet<ActionNodeSO>();
        HashSet<CombatComboSO> visitedCombos = new HashSet<CombatComboSO>();
        CollectIntrinsicFeatureBaseEntryBindings(features, bindings, bindingKeys, visitedNodes, visitedCombos);

        for (int i = 0; i < bindings.Count; i++)
        {
            CombatBoundEntry binding = bindings[i];
            if (!binding.IsValid)
                continue;

            AppendGrantedSkillFeatureBindings(
                binding.entry,
                binding.action,
                binding.phaseIndex,
                output);
        }
    }

    private static bool IsBoundEntryRelevantToSkill(in CombatBoundEntry boundEntry, CombatSkillSO skill)
    {
        if (!boundEntry.IsValid || skill == null)
            return false;

        if (boundEntry.ownerSkill != null)
            return boundEntry.ownerSkill == skill;

        return SkillOwnsAction(skill, boundEntry.action);
    }

    private static bool SkillOwnsAction(CombatSkillSO skill, CombatActionSO action)
    {
        if (skill == null || action == null)
            return false;

        if (skill.action == action)
            return true;
        if (ComboContainsAction(skill.combo, action))
            return true;
        if (ComboContainsAction(skill.groundAttackCombo, action))
            return true;
        if (ComboContainsAction(skill.airAttackCombo, action))
            return true;
        if (ActionGraphContainsAction(skill.starterNode, action, new HashSet<ActionNodeSO>()))
            return true;
        if (ActionGraphContainsAction(skill.groundAttackStarterNode, action, new HashSet<ActionNodeSO>()))
            return true;
        if (ActionGraphContainsAction(skill.airAttackStarterNode, action, new HashSet<ActionNodeSO>()))
            return true;
        if (FeaturesReferenceAction(skill.features, action))
            return true;

        return false;
    }

    private static bool ComboContainsAction(CombatComboSO combo, CombatActionSO action)
    {
        if (combo == null || action == null)
            return false;

        return combo.ContainsActionInGraph(action);
    }

    private static bool ActionGraphContainsAction(
        ActionNodeSO node,
        CombatActionSO action,
        HashSet<ActionNodeSO> visited)
    {
        if (node == null || action == null || visited == null || !visited.Add(node))
            return false;

        if (node.action == action)
            return true;
        if (ComboContainsAction(node.combo, action))
            return true;

        ActionTransitionSO[] transitions = node.transitions;
        if (transitions == null || transitions.Length == 0)
            return false;

        for (int i = 0; i < transitions.Length; i++)
        {
            ActionNodeSO target = transitions[i] != null ? transitions[i].targetNode : null;
            if (ActionGraphContainsAction(target, action, visited))
                return true;
        }

        return false;
    }

    private static bool IsBoundEntryRelevantToCombo(in CombatBoundEntry boundEntry, CombatComboSO combo)
    {
        if (!boundEntry.IsValid || combo == null)
            return false;

        if (boundEntry.ownerCombo != null)
            return boundEntry.ownerCombo == combo;

        return ComboContainsAction(combo, boundEntry.action);
    }

    private static void CollectIntrinsicGrantedSkillFeatureBindings(
        CombatSkillSO skill,
        List<GrantedSkillFeatureBinding> output)
    {
        if (skill == null || output == null)
            return;

        List<CombatBoundEntry> bindings = new List<CombatBoundEntry>();
        CollectIntrinsicSkillBaseEntryBindings(skill, bindings);
        for (int i = 0; i < bindings.Count; i++)
        {
            CombatBoundEntry binding = bindings[i];
            if (!binding.IsValid)
                continue;

            AppendGrantedSkillFeatureBindings(
                binding.entry,
                binding.action,
                binding.phaseIndex,
                output);
        }
    }

    private static void CollectIntrinsicGrantedSkillFeatureBindings(
        CombatComboSO combo,
        List<GrantedSkillFeatureBinding> output)
    {
        if (combo == null || output == null)
            return;

        List<CombatBoundEntry> bindings = new List<CombatBoundEntry>();
        combo.CollectBaseEntryBindings(bindings);
        for (int i = 0; i < bindings.Count; i++)
        {
            CombatBoundEntry binding = bindings[i];
            if (!binding.IsValid)
                continue;

            AppendGrantedSkillFeatureBindings(
                binding.entry,
                binding.action,
                binding.phaseIndex,
                output);
        }
    }

    private static void AppendIntrinsicGrantedSkillFeatures(
        CombatSkillSO skill,
        List<SkillFeatureSO> output)
    {
        if (skill == null || output == null)
            return;

        List<CombatBoundEntry> bindings = new List<CombatBoundEntry>();
        CollectIntrinsicSkillBaseEntryBindings(skill, bindings);
        for (int i = 0; i < bindings.Count; i++)
        {
            CombatBoundEntry binding = bindings[i];
            if (!binding.IsValid || binding.entry == null || binding.entry.grantedSkillFeatures == null)
                continue;

            for (int featureIndex = 0; featureIndex < binding.entry.grantedSkillFeatures.Length; featureIndex++)
            {
                SkillFeatureSO grantedFeature = binding.entry.grantedSkillFeatures[featureIndex];
                if (grantedFeature != null)
                    output.Add(grantedFeature);
            }
        }
    }

    private static bool TryFindIntrinsicGrantedFeature<TFeature>(CombatSkillSO skill, out TFeature feature)
        where TFeature : SkillFeatureSO
    {
        if (skill != null)
        {
            List<CombatBoundEntry> bindings = new List<CombatBoundEntry>();
            CollectIntrinsicSkillBaseEntryBindings(skill, bindings);
            for (int i = 0; i < bindings.Count; i++)
            {
                CombatBoundEntry binding = bindings[i];
                if (!binding.IsValid || binding.entry == null || binding.entry.grantedSkillFeatures == null)
                    continue;

                for (int featureIndex = 0; featureIndex < binding.entry.grantedSkillFeatures.Length; featureIndex++)
                {
                    if (binding.entry.grantedSkillFeatures[featureIndex] is TFeature typedFeature)
                    {
                        feature = typedFeature;
                        return true;
                    }
                }
            }
        }

        feature = null;
        return false;
    }

    private static void CollectIntrinsicSkillBaseEntryBindings(
        CombatSkillSO skill,
        List<CombatBoundEntry> output)
    {
        if (skill == null || output == null)
            return;

        skill.CollectBaseEntryBindings(output);

        HashSet<int> bindingKeys = new HashSet<int>();
        for (int i = 0; i < output.Count; i++)
        {
            CombatBoundEntry binding = output[i];
            if (!binding.IsValid)
                continue;

            bindingKeys.Add(ComputeIntrinsicBindingKey(binding.entry, binding.action, binding.phaseIndex));
        }

        HashSet<ActionNodeSO> visitedNodes = new HashSet<ActionNodeSO>();
        HashSet<CombatComboSO> visitedCombos = new HashSet<CombatComboSO>();
        CollectIntrinsicGraphBaseEntryBindings(skill.starterNode, output, bindingKeys, visitedNodes, visitedCombos);
        CollectIntrinsicGraphBaseEntryBindings(skill.groundAttackStarterNode, output, bindingKeys, visitedNodes, visitedCombos);
        CollectIntrinsicGraphBaseEntryBindings(skill.airAttackStarterNode, output, bindingKeys, visitedNodes, visitedCombos);
        CollectIntrinsicFeatureBaseEntryBindings(skill.features, output, bindingKeys, visitedNodes, visitedCombos);
    }

    private static void CollectIntrinsicFeatureBaseEntryBindings(
        SkillFeatureSO[] features,
        List<CombatBoundEntry> output,
        HashSet<int> bindingKeys,
        HashSet<ActionNodeSO> visitedNodes,
        HashSet<CombatComboSO> visitedCombos)
    {
        if (features == null || features.Length == 0 || output == null)
            return;

        for (int i = 0; i < features.Length; i++)
        {
            if (features[i] is not GuardFeatureSO guardFeature)
                continue;

            AppendGuardCounterReferencedBaseEntryBindings(
                guardFeature,
                output,
                bindingKeys,
                visitedNodes,
                visitedCombos);
        }
    }

    private static void AppendGuardCounterReferencedBaseEntryBindings(
        GuardFeatureSO guardFeature,
        List<CombatBoundEntry> output,
        HashSet<int> bindingKeys,
        HashSet<ActionNodeSO> visitedNodes,
        HashSet<CombatComboSO> visitedCombos)
    {
        if (guardFeature == null || output == null)
            return;

        GuardCounterConfig counter = guardFeature.Counter;
        if (counter == null || !counter.enabled)
            return;

        CollectIntrinsicActionBaseEntryBindings(counter.ResolveShortAction(), output, bindingKeys);
        CollectIntrinsicActionBaseEntryBindings(counter.longPressAction, output, bindingKeys);
        CollectIntrinsicGraphBaseEntryBindings(
            counter.transition != null ? counter.transition.targetNode : null,
            output,
            bindingKeys,
            visitedNodes ?? new HashSet<ActionNodeSO>(),
            visitedCombos ?? new HashSet<CombatComboSO>());
    }

    private static bool FeaturesReferenceAction(SkillFeatureSO[] features, CombatActionSO action)
    {
        if (features == null || features.Length == 0 || action == null)
            return false;

        for (int i = 0; i < features.Length; i++)
        {
            if (features[i] is not GuardFeatureSO guardFeature)
                continue;

            GuardCounterConfig counter = guardFeature.Counter;
            if (counter == null || !counter.enabled)
                continue;

            if (counter.ResolveShortAction() == action || counter.longPressAction == action)
                return true;

            ActionNodeSO targetNode = counter.transition != null ? counter.transition.targetNode : null;
            if (ActionGraphContainsAction(targetNode, action, new HashSet<ActionNodeSO>()))
                return true;
        }

        return false;
    }

    private static void CollectIntrinsicGraphBaseEntryBindings(
        ActionNodeSO node,
        List<CombatBoundEntry> output,
        HashSet<int> bindingKeys,
        HashSet<ActionNodeSO> visitedNodes,
        HashSet<CombatComboSO> visitedCombos)
    {
        if (node == null || output == null || visitedNodes == null || !visitedNodes.Add(node))
            return;

        CollectIntrinsicActionBaseEntryBindings(node.action, output, bindingKeys);
        CollectIntrinsicComboBaseEntryBindings(node.combo, output, bindingKeys, visitedCombos);

        ActionTransitionSO[] transitions = node.transitions;
        if (transitions == null || transitions.Length == 0)
            return;

        for (int i = 0; i < transitions.Length; i++)
        {
            ActionNodeSO target = transitions[i] != null ? transitions[i].targetNode : null;
            CollectIntrinsicGraphBaseEntryBindings(target, output, bindingKeys, visitedNodes, visitedCombos);
        }
    }

    private static void CollectIntrinsicComboBaseEntryBindings(
        CombatComboSO combo,
        List<CombatBoundEntry> output,
        HashSet<int> bindingKeys,
        HashSet<CombatComboSO> visitedCombos)
    {
        if (combo == null || output == null || visitedCombos == null || !visitedCombos.Add(combo))
        {
            return;
        }

        List<CombatBoundEntry> collected = new List<CombatBoundEntry>();
        combo.CollectBaseEntryBindings(collected);
        for (int i = 0; i < collected.Count; i++)
        {
            CombatBoundEntry binding = collected[i];
            if (!binding.IsValid)
                continue;

            int key = ComputeIntrinsicBindingKey(binding.entry, binding.action, binding.phaseIndex);
            if (bindingKeys != null && !bindingKeys.Add(key))
                continue;

            output.Add(binding);
        }
    }

    private static void CollectIntrinsicActionBaseEntryBindings(
        CombatActionSO action,
        List<CombatBoundEntry> output,
        HashSet<int> bindingKeys)
    {
        if (action == null || output == null)
            return;

        AppendUniqueIntrinsicBindings(action.baseEntries, action, phaseIndex: -1, output, bindingKeys);

        CombatActionPhase[] phases = action.phases;
        if (phases == null || phases.Length == 0)
            return;

        for (int i = 0; i < phases.Length; i++)
        {
            CombatActionPhase phase = phases[i];
            AppendUniqueIntrinsicBindings(
                phase != null ? phase.baseEntries : null,
                action,
                i,
                output,
                bindingKeys);
        }
    }

    private static void AppendUniqueIntrinsicBindings(
        CombatEntrySO[] entries,
        CombatActionSO action,
        int phaseIndex,
        List<CombatBoundEntry> output,
        HashSet<int> bindingKeys)
    {
        if (entries == null || entries.Length == 0 || action == null || output == null)
            return;

        for (int i = 0; i < entries.Length; i++)
        {
            CombatEntrySO entry = entries[i];
            if (entry == null)
                continue;

            int key = ComputeIntrinsicBindingKey(entry, action, phaseIndex);
            if (bindingKeys != null && !bindingKeys.Add(key))
                continue;

            output.Add(phaseIndex < 0
                ? CombatBoundEntry.CreateAction(action, entry, ownerSkill: null, ownerCombo: null)
                : CombatBoundEntry.CreatePhase(action, phaseIndex, entry, ownerSkill: null, ownerCombo: null));
        }
    }

    private static int ComputeIntrinsicBindingKey(CombatEntrySO entry, CombatActionSO action, int phaseIndex)
    {
        unchecked
        {
            int hash = 17;
            hash = (hash * 31) + (entry != null ? entry.GetInstanceID() : 0);
            hash = (hash * 31) + (action != null ? action.GetInstanceID() : 0);
            hash = (hash * 31) + phaseIndex;
            return hash;
        }
    }
}
