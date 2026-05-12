using System;
using System.Collections.Generic;
using UnityEngine;

public static class AbilityCardEntryCollector
{
    private struct PayloadActionContext
    {
        public CombatActionSO action;
        public CombatSkillSO ownerSkill;
        public CombatComboSO ownerCombo;
    }

    public static void CollectRecords(
        AbilityCardDefinitionSO card,
        AbilityCardCollectionManager collection,
        List<AbilityCardAffixRecord> output,
        IReadOnlyCollection<string> equippedAffixIds = null)
    {
        if (output == null)
            return;

        output.Clear();
        if (card == null)
            return;

        var grouped = new Dictionary<string, AbilityCardAffixRecord>(StringComparer.Ordinal);
        var ordered = new List<AbilityCardAffixRecord>();
        var payloadActions = new HashSet<CombatActionSO>();
        var payloadSkills = new HashSet<CombatSkillSO>();
        var payloadCombos = new HashSet<CombatComboSO>();
        var payloadActionNodes = new HashSet<ActionNodeSO>();
        var baseBindings = new List<CombatBoundEntry>();
        var availableBindings = new List<CombatBoundEntry>();

        CollectPayloads(card, payloadActions, payloadSkills, payloadCombos, payloadActionNodes);
        RegisterCardEntries(card, card.baseEntries, isBase: true, isAvailable: false, grouped, ordered);
        RegisterCardEntries(card, card.availableEntries, isBase: false, isAvailable: true, grouped, ordered);

        foreach (CombatActionSO action in payloadActions)
            CollectBindings(action, baseBindings, availableBindings);
        foreach (CombatSkillSO skill in payloadSkills)
            CollectBindings(skill, baseBindings, availableBindings);
        foreach (CombatComboSO combo in payloadCombos)
            CollectBindings(combo, baseBindings, availableBindings);
        foreach (ActionNodeSO actionNode in payloadActionNodes)
            CollectBindings(actionNode, baseBindings, availableBindings);

        for (int i = 0; i < baseBindings.Count; i++)
            RegisterBinding(card, baseBindings[i], isBase: true, isAvailable: false, grouped, ordered);
        for (int i = 0; i < availableBindings.Count; i++)
            RegisterBinding(card, availableBindings[i], isBase: false, isAvailable: true, grouped, ordered);

        for (int i = 0; i < ordered.Count; i++)
        {
            AbilityCardAffixRecord record = ordered[i];
            string affixId = record.AffixId;
            record.isDiscovered = record.isBase || (collection != null && collection.IsAffixDiscovered(card, affixId));
            record.isOptionalEquipped = ContainsAffixId(equippedAffixIds, affixId);
            record.isEquipped = record.isBase || record.isOptionalEquipped;
            output.Add(record);
        }

        output.Sort(CompareRecords);
    }

    public static bool TryResolveRecord(
        AbilityCardDefinitionSO card,
        AbilityCardCollectionManager collection,
        string affixId,
        IReadOnlyCollection<string> equippedAffixIds,
        out AbilityCardAffixRecord record)
    {
        record = null;
        string normalizedAffixId = AbilityCardIdUtility.NormalizeId(affixId);
        if (card == null || string.IsNullOrEmpty(normalizedAffixId))
            return false;

        var buffer = new List<AbilityCardAffixRecord>();
        CollectRecords(card, collection, buffer, equippedAffixIds);
        for (int i = 0; i < buffer.Count; i++)
        {
            AbilityCardAffixRecord candidate = buffer[i];
            if (candidate != null && string.Equals(candidate.AffixId, normalizedAffixId, StringComparison.Ordinal))
            {
                record = candidate;
                return true;
            }
        }

        return false;
    }

    public static void CollectRuntimeBoundEntries(
        AbilityCardDefinitionSO card,
        AbilityCardCollectionManager collection,
        IReadOnlyCollection<string> equippedAffixIds,
        List<CombatBoundEntry> output)
    {
        if (output == null)
            return;

        output.Clear();
        if (card == null)
            return;

        var records = new List<AbilityCardAffixRecord>();
        CollectRecords(card, collection, records, equippedAffixIds);
        for (int i = 0; i < records.Count; i++)
            AppendRuntimeBoundEntries(card, records[i], output);
    }

    public static AbilityCardAffixRecord CreateStandaloneRecord(
        CombatEntrySO entry,
        bool discovered = true,
        bool equipped = false)
    {
        return AbilityCardAffixRecord.CreateStandalone(entry, discovered, equipped);
    }

    public static AbilityCardAffixRecord CreateContextualRecord(
        AbilityCardDefinitionSO card,
        AbilityCardCollectionManager collection,
        CombatEntrySO entry,
        IReadOnlyCollection<string> equippedAffixIds = null,
        bool discovered = true,
        bool equipped = false)
    {
        if (entry == null)
            return null;

        string affixId = ResolveAffixId(entry);
        if (!string.IsNullOrEmpty(affixId) && card != null)
        {
            var records = new List<AbilityCardAffixRecord>();
            CollectRecords(card, collection, records, equippedAffixIds);
            for (int i = 0; i < records.Count; i++)
            {
                AbilityCardAffixRecord record = records[i];
                if (record == null || !string.Equals(record.AffixId, affixId, StringComparison.Ordinal))
                    continue;

                AbilityCardAffixRecord contextual = record.Clone();
                contextual.isBase = false;
                contextual.isAvailable = true;
                contextual.isDiscovered = discovered;
                contextual.isOptionalEquipped = equipped;
                contextual.isEquipped = equipped;
                return contextual;
            }
        }

        return CreateStandaloneRecord(entry, discovered, equipped);
    }

    private static void CollectPayloads(
        AbilityCardDefinitionSO card,
        HashSet<CombatActionSO> actions,
        HashSet<CombatSkillSO> skills,
        HashSet<CombatComboSO> combos,
        HashSet<ActionNodeSO> actionNodes)
    {
        if (card == null || card.linkedNodes == null)
            return;

        for (int i = 0; i < card.linkedNodes.Length; i++)
        {
            CombatSkillTreeNodeSO node = card.linkedNodes[i];
            if (node == null)
                continue;

            switch (card.kind)
            {
                case AbilityCardKind.Skill:
                    CollectSkills(node.unlockedSkills, skills);
                    break;

                case AbilityCardKind.Combo:
                    CollectCombos(node.unlockedLightCombos, combos);
                    break;

                case AbilityCardKind.Derive:
                    CollectSkills(node.unlockedSkills, skills);
                    CollectCombos(node.unlockedLightCombos, combos);

                    CombatBranchOptionSO[] branchOptions = node.unlockedBranchOptions;
                    if (branchOptions == null)
                        break;

                    for (int branchIndex = 0; branchIndex < branchOptions.Length; branchIndex++)
                    {
                        CombatBranchOptionSO option = branchOptions[branchIndex];
                        if (option == null)
                            continue;

                        CollectActions(option.grantedActions, actions);
                        CollectSkills(option.grantedSkills, skills);
                        CollectCombos(option.grantedLightCombos, combos);
                        CollectActionNodes(option.grantedActionGraphNodes, actionNodes);
                    }
                    break;
            }
        }
    }

    private static void CollectActions(CombatActionSO[] source, HashSet<CombatActionSO> output)
    {
        if (source == null || output == null)
            return;

        for (int i = 0; i < source.Length; i++)
        {
            CombatActionSO action = source[i];
            if (action != null)
                output.Add(action);
        }
    }

    private static void CollectSkills(CombatSkillSO[] source, HashSet<CombatSkillSO> output)
    {
        if (source == null || output == null)
            return;

        for (int i = 0; i < source.Length; i++)
        {
            CombatSkillSO skill = source[i];
            if (skill != null)
                output.Add(skill);
        }
    }

    private static void CollectCombos(CombatComboSO[] source, HashSet<CombatComboSO> output)
    {
        if (source == null || output == null)
            return;

        for (int i = 0; i < source.Length; i++)
        {
            CombatComboSO combo = source[i];
            if (combo != null)
                output.Add(combo);
        }
    }

    private static void CollectActionNodes(ActionNodeSO[] source, HashSet<ActionNodeSO> output)
    {
        if (source == null || output == null)
            return;

        for (int i = 0; i < source.Length; i++)
        {
            ActionNodeSO actionNode = source[i];
            if (actionNode != null)
                output.Add(actionNode);
        }
    }

    private static void CollectBindings(
        CombatActionSO action,
        List<CombatBoundEntry> baseBindings,
        List<CombatBoundEntry> availableBindings)
    {
        if (action == null)
            return;

        action.CollectBaseEntryBindings(baseBindings);
        action.CollectAvailableEntryBindings(availableBindings);
    }

    private static void CollectBindings(
        CombatSkillSO skill,
        List<CombatBoundEntry> baseBindings,
        List<CombatBoundEntry> availableBindings)
    {
        if (skill == null)
            return;

        skill.CollectBaseEntryBindings(baseBindings);
        skill.CollectAvailableEntryBindings(availableBindings);
        CollectBindings(skill.starterNode, baseBindings, availableBindings, skill);
        CollectBindings(skill.groundAttackStarterNode, baseBindings, availableBindings, skill);
        CollectBindings(skill.airAttackStarterNode, baseBindings, availableBindings, skill);
        skill.groundAttackCombo?.CollectBaseEntryBindings(baseBindings);
        skill.groundAttackCombo?.CollectAvailableEntryBindings(availableBindings, skill);
        skill.airAttackCombo?.CollectBaseEntryBindings(baseBindings);
        skill.airAttackCombo?.CollectAvailableEntryBindings(availableBindings, skill);
    }

    private static void CollectBindings(
        CombatComboSO combo,
        List<CombatBoundEntry> baseBindings,
        List<CombatBoundEntry> availableBindings)
    {
        if (combo == null)
            return;

        combo.CollectBaseEntryBindings(baseBindings);
        combo.CollectAvailableEntryBindings(availableBindings);
    }

    private static void CollectBindings(
        ActionNodeSO actionNode,
        List<CombatBoundEntry> baseBindings,
        List<CombatBoundEntry> availableBindings,
        CombatSkillSO ownerSkill = null)
    {
        if (actionNode == null)
            return;

        CombatEntryGraphBindingCollector.CollectBaseEntryBindings(actionNode, baseBindings);
        CombatEntryGraphBindingCollector.CollectAvailableEntryBindings(actionNode, availableBindings, ownerSkill);
    }

    private static void RegisterCardEntries(
        AbilityCardDefinitionSO card,
        CombatEntrySO[] entries,
        bool isBase,
        bool isAvailable,
        Dictionary<string, AbilityCardAffixRecord> grouped,
        List<AbilityCardAffixRecord> ordered)
    {
        if (entries == null || grouped == null || ordered == null)
            return;

        for (int i = 0; i < entries.Length; i++)
            RegisterCardEntry(card, entries[i], isBase, isAvailable, grouped, ordered);
    }

    private static void RegisterCardEntry(
        AbilityCardDefinitionSO card,
        CombatEntrySO entry,
        bool isBase,
        bool isAvailable,
        Dictionary<string, AbilityCardAffixRecord> grouped,
        List<AbilityCardAffixRecord> ordered)
    {
        if (entry == null)
            return;

        string affixId = ResolveAffixId(entry);
        if (string.IsNullOrEmpty(affixId))
            return;

        AbilityCardAffixRecord record = GetOrCreateRecord(card, entry, affixId, grouped, ordered);
        record.isBase |= isBase;
        record.isAvailable |= isAvailable;
        record.AddBindingSite(AbilityCardAffixBindingSite.CreateCard(isBase, isAvailable));
    }

    private static void RegisterBinding(
        AbilityCardDefinitionSO card,
        in CombatBoundEntry binding,
        bool isBase,
        bool isAvailable,
        Dictionary<string, AbilityCardAffixRecord> grouped,
        List<AbilityCardAffixRecord> ordered)
    {
        CombatEntrySO entry = binding.entry;
        if (entry == null)
            return;

        string affixId = ResolveAffixId(entry);
        if (string.IsNullOrEmpty(affixId))
            return;

        AbilityCardAffixRecord record = GetOrCreateRecord(card, entry, affixId, grouped, ordered);
        record.isBase |= isBase;
        record.isAvailable |= isAvailable;
        record.AddBindingSite(AbilityCardAffixBindingSite.Create(binding, isBase, isAvailable));
    }

    private static AbilityCardAffixRecord GetOrCreateRecord(
        AbilityCardDefinitionSO card,
        CombatEntrySO entry,
        string affixId,
        Dictionary<string, AbilityCardAffixRecord> grouped,
        List<AbilityCardAffixRecord> ordered)
    {
        if (!grouped.TryGetValue(affixId, out AbilityCardAffixRecord record))
        {
            record = new AbilityCardAffixRecord(affixId, entry);
            grouped.Add(affixId, record);
            ordered.Add(record);
        }
        else if (!ReferenceEquals(record.Entry, entry) && !AreEntriesEquivalent(record.Entry, entry))
        {
            string cardName = card != null ? card.DisplayName : "Unknown Card";
            Debug.LogWarning(
                $"Ability card '{cardName}' contains multiple CombatEntry assets with the same entryId '{affixId}'. " +
                $"UI/runtime will use the first one it encountered.");
        }

        return record;
    }

    private static void AppendRuntimeBoundEntries(
        AbilityCardDefinitionSO card,
        AbilityCardAffixRecord record,
        List<CombatBoundEntry> output)
    {
        if (card == null || record == null || record.Entry == null || output == null)
            return;

        IReadOnlyList<AbilityCardAffixBindingSite> bindingSites = record.BindingSites;
        for (int i = 0; i < bindingSites.Count; i++)
        {
            AbilityCardAffixBindingSite site = bindingSites[i];
            bool shouldApply = site.isBase
                ? site.IsCardBound
                : site.isAvailable && record.isOptionalEquipped;

            if (!shouldApply)
                continue;

            switch (site.scopeKind)
            {
                case AbilityCardAffixBindingScopeKind.Card:
                    AppendCardWideRuntimeEntries(card, record.Entry, output);
                    break;

                case AbilityCardAffixBindingScopeKind.Action:
                    if (site.action != null)
                        output.Add(CombatBoundEntry.CreateAction(site.action, record.Entry, site.ownerSkill, site.ownerCombo));
                    break;

                case AbilityCardAffixBindingScopeKind.Phase:
                    if (site.action != null && site.phaseIndex >= 0)
                        output.Add(CombatBoundEntry.CreatePhase(site.action, site.phaseIndex, record.Entry, site.ownerSkill, site.ownerCombo));
                    break;
            }
        }
    }

    private static void AppendCardWideRuntimeEntries(
        AbilityCardDefinitionSO card,
        CombatEntrySO entry,
        List<CombatBoundEntry> output)
    {
        if (card == null || entry == null || output == null)
            return;

        var contexts = new List<PayloadActionContext>();
        CollectPayloadActionContexts(card, contexts);
        for (int i = 0; i < contexts.Count; i++)
        {
            PayloadActionContext context = contexts[i];
            if (context.action == null)
                continue;

            output.Add(CombatBoundEntry.CreateAction(context.action, entry, context.ownerSkill, context.ownerCombo));
        }
    }

    private static void CollectPayloadActionContexts(
        AbilityCardDefinitionSO card,
        List<PayloadActionContext> output)
    {
        output.Clear();
        if (card == null || output == null)
            return;

        var payloadSkills = new HashSet<CombatSkillSO>();
        var payloadCombos = new HashSet<CombatComboSO>();
        var payloadActions = new HashSet<CombatActionSO>();
        var payloadActionNodes = new HashSet<ActionNodeSO>();
        CollectPayloads(card, payloadActions, payloadSkills, payloadCombos, payloadActionNodes);

        foreach (CombatActionSO action in payloadActions)
            AddPayloadActionContext(output, action, ownerSkill: null, ownerCombo: null);

        foreach (CombatSkillSO skill in payloadSkills)
        {
            AddPayloadActionContext(output, skill.action, skill, null);
            CollectComboActionContexts(skill.combo, skill, output);
            CollectNodeActionContexts(skill.starterNode, skill, output, new HashSet<CombatComboSO>(), new HashSet<ActionNodeSO>());
            CollectNodeActionContexts(skill.groundAttackStarterNode, skill, output, new HashSet<CombatComboSO>(), new HashSet<ActionNodeSO>());
            CollectNodeActionContexts(skill.airAttackStarterNode, skill, output, new HashSet<CombatComboSO>(), new HashSet<ActionNodeSO>());
            CollectComboActionContexts(skill.groundAttackCombo, skill, output);
            CollectComboActionContexts(skill.airAttackCombo, skill, output);
        }

        foreach (CombatComboSO combo in payloadCombos)
            CollectComboActionContexts(combo, ownerSkill: null, output);

        foreach (ActionNodeSO actionNode in payloadActionNodes)
            CollectNodeActionContexts(actionNode, ownerSkill: null, output, new HashSet<CombatComboSO>(), new HashSet<ActionNodeSO>());
    }

    private static void CollectComboActionContexts(
        CombatComboSO combo,
        CombatSkillSO ownerSkill,
        List<PayloadActionContext> output)
    {
        if (combo == null || output == null)
            return;

        CollectComboActionContextsRecursive(combo, ownerSkill, output, new HashSet<CombatComboSO>(), new HashSet<ActionNodeSO>());
    }

    private static void CollectComboActionContextsRecursive(
        CombatComboSO combo,
        CombatSkillSO ownerSkill,
        List<PayloadActionContext> output,
        HashSet<CombatComboSO> visitedCombos,
        HashSet<ActionNodeSO> visitedNodes)
    {
        if (combo == null || output == null || visitedCombos == null || !visitedCombos.Add(combo))
            return;

        if (combo.actions != null)
        {
            for (int i = 0; i < combo.actions.Length; i++)
                AddPayloadActionContext(output, combo.actions[i], ownerSkill, combo);
        }

        CollectTransitionActionContexts(combo.graphTransitions, ownerSkill, output, visitedCombos, visitedNodes);
    }

    private static void CollectTransitionActionContexts(
        CombatComboGraphTransitionSet[] transitionSets,
        CombatSkillSO ownerSkill,
        List<PayloadActionContext> output,
        HashSet<CombatComboSO> visitedCombos,
        HashSet<ActionNodeSO> visitedNodes)
    {
        if (transitionSets == null || output == null)
            return;

        for (int i = 0; i < transitionSets.Length; i++)
        {
            CombatComboGraphTransitionSet set = transitionSets[i];
            if (set == null || set.transitions == null)
                continue;

            for (int t = 0; t < set.transitions.Length; t++)
                CollectNodeActionContexts(set.transitions[t] != null ? set.transitions[t].targetNode : null, ownerSkill, output, visitedCombos, visitedNodes);
        }
    }

    private static void CollectNodeActionContexts(
        ActionNodeSO node,
        CombatSkillSO ownerSkill,
        List<PayloadActionContext> output,
        HashSet<CombatComboSO> visitedCombos,
        HashSet<ActionNodeSO> visitedNodes)
    {
        if (node == null || output == null || visitedNodes == null || !visitedNodes.Add(node))
            return;

        // Standalone branch actions should still receive card-wide entries even when runtime combo state has ended.
        AddPayloadActionContext(output, node.action, ownerSkill, ownerCombo: null);
        CollectComboActionContextsRecursive(node.combo, ownerSkill, output, visitedCombos, visitedNodes);

        if (node.transitions == null)
            return;

        for (int i = 0; i < node.transitions.Length; i++)
            CollectNodeActionContexts(node.transitions[i] != null ? node.transitions[i].targetNode : null, ownerSkill, output, visitedCombos, visitedNodes);
    }

    private static void AddPayloadActionContext(
        List<PayloadActionContext> output,
        CombatActionSO action,
        CombatSkillSO ownerSkill,
        CombatComboSO ownerCombo)
    {
        if (output == null || action == null)
            return;

        for (int i = 0; i < output.Count; i++)
        {
            PayloadActionContext existing = output[i];
            if (existing.action == action &&
                existing.ownerSkill == ownerSkill &&
                existing.ownerCombo == ownerCombo)
            {
                return;
            }
        }

        output.Add(new PayloadActionContext
        {
            action = action,
            ownerSkill = ownerSkill,
            ownerCombo = ownerCombo
        });
    }

    private static string ResolveAffixId(CombatEntrySO entry)
    {
        if (entry == null)
            return string.Empty;

        string normalized = AbilityCardIdUtility.NormalizeId(entry.entryId);
        if (!string.IsNullOrEmpty(normalized))
            return normalized;

        return AbilityCardIdUtility.NormalizeId(entry.name);
    }

    private static bool ContainsAffixId(IReadOnlyCollection<string> affixIds, string affixId)
    {
        if (affixIds == null || string.IsNullOrEmpty(affixId))
            return false;

        foreach (string value in affixIds)
        {
            if (string.Equals(AbilityCardIdUtility.NormalizeId(value), affixId, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static int CompareRecords(AbilityCardAffixRecord left, AbilityCardAffixRecord right)
    {
        if (ReferenceEquals(left, right))
            return 0;
        if (left == null)
            return 1;
        if (right == null)
            return -1;

        int baseComparison = right.isBase.CompareTo(left.isBase);
        if (baseComparison != 0)
            return baseComparison;

        int discoveredComparison = right.isDiscovered.CompareTo(left.isDiscovered);
        if (discoveredComparison != 0)
            return discoveredComparison;

        return string.Compare(left.AffixId, right.AffixId, StringComparison.Ordinal);
    }

    private static bool AreEntriesEquivalent(CombatEntrySO left, CombatEntrySO right)
    {
        if (ReferenceEquals(left, right))
            return true;
        if (left == null || right == null)
            return false;
        if (!string.Equals(left.description, right.description, StringComparison.Ordinal))
            return false;

        return HaveEquivalentModifiers(left.statModifiers, right.statModifiers);
    }

    private static bool HaveEquivalentModifiers(
        ActorStatModifierDefinition[] left,
        ActorStatModifierDefinition[] right)
    {
        int leftCount = left != null ? left.Length : 0;
        int rightCount = right != null ? right.Length : 0;
        if (leftCount != rightCount)
            return false;

        for (int i = 0; i < leftCount; i++)
        {
            if (left[i].statId != right[i].statId ||
                left[i].operation != right[i].operation ||
                !Mathf.Approximately(left[i].value, right[i].value))
            {
                return false;
            }
        }

        return true;
    }
}
