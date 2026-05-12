using System;
using System.Collections.Generic;

public sealed class ResolvedAbilityLoadout
{
    public CombatSkillSO skill1;
    public CombatSkillSO skill2;
    public CombatComboSO combo;
    public readonly List<string> runtimeTags = new();
    public readonly List<CombatEntrySO> runtimeEntries = new();
}

public static class AbilityCardResolver
{
    public static ResolvedAbilityLoadout Resolve(
        AbilityCardCollectionManager collection,
        AbilityCardDefinitionSO comboCard,
        AbilityCardDefinitionSO skillCard1,
        AbilityCardDefinitionSO skillCard2,
        IReadOnlyList<AbilityCardDefinitionSO> comboDeriveCards,
        IReadOnlyList<AbilityCardDefinitionSO> skill1DeriveCards,
        IReadOnlyList<AbilityCardDefinitionSO> skill2DeriveCards)
    {
        var resolved = new ResolvedAbilityLoadout();
        var tagSet = new HashSet<string>(StringComparer.Ordinal);
        var entrySet = new HashSet<CombatEntrySO>();

        resolved.combo = ResolvePrimaryCombo(collection, comboCard);
        resolved.skill1 = ResolvePrimarySkill(collection, skillCard1);
        resolved.skill2 = ResolvePrimarySkill(collection, skillCard2);

        CollectRuntimeEffects(collection, comboCard, tagSet, entrySet);
        CollectRuntimeEffects(collection, skillCard1, tagSet, entrySet);
        CollectRuntimeEffects(collection, skillCard2, tagSet, entrySet);

        CollectRuntimeEffects(collection, comboDeriveCards, tagSet, entrySet);
        CollectRuntimeEffects(collection, skill1DeriveCards, tagSet, entrySet);
        CollectRuntimeEffects(collection, skill2DeriveCards, tagSet, entrySet);

        foreach (string tag in tagSet)
            resolved.runtimeTags.Add(tag);

        foreach (CombatEntrySO entry in entrySet)
            resolved.runtimeEntries.Add(entry);

        return resolved;
    }

    public static CombatSkillSO ResolvePrimarySkill(AbilityCardCollectionManager collection, AbilityCardDefinitionSO card)
    {
        if (collection == null || card == null || card.kind != AbilityCardKind.Skill)
            return null;

        CombatSkillTreeNodeSO[] nodes = card.linkedNodes;
        if (nodes == null || nodes.Length == 0)
            return null;

        for (int i = nodes.Length - 1; i >= 0; i--)
        {
            CombatSkillTreeNodeSO node = nodes[i];
            if (node == null || !collection.IsNodeUnlocked(node))
                continue;

            CombatSkillSO skill = ResolveFirstSkill(node);
            if (skill != null)
                return skill;
        }

        return null;
    }

    public static CombatComboSO ResolvePrimaryCombo(AbilityCardCollectionManager collection, AbilityCardDefinitionSO card)
    {
        if (collection == null || card == null || card.kind != AbilityCardKind.Combo)
            return null;

        CombatSkillTreeNodeSO[] nodes = card.linkedNodes;
        if (nodes == null || nodes.Length == 0)
            return null;

        for (int i = nodes.Length - 1; i >= 0; i--)
        {
            CombatSkillTreeNodeSO node = nodes[i];
            if (node == null || !collection.IsNodeUnlocked(node))
                continue;

            CombatComboSO combo = ResolveFirstCombo(node);
            if (combo != null)
                return combo;
        }

        return null;
    }

    private static void CollectRuntimeEffects(
        AbilityCardCollectionManager collection,
        IReadOnlyList<AbilityCardDefinitionSO> cards,
        HashSet<string> tags,
        HashSet<CombatEntrySO> entries)
    {
        if (cards == null)
            return;

        for (int i = 0; i < cards.Count; i++)
            CollectRuntimeEffects(collection, cards[i], tags, entries);
    }

    private static void CollectRuntimeEffects(
        AbilityCardCollectionManager collection,
        AbilityCardDefinitionSO card,
        HashSet<string> tags,
        HashSet<CombatEntrySO> entries)
    {
        if (collection == null || card == null || tags == null || entries == null)
            return;
        if (!collection.IsCardUnlocked(card))
            return;

        CombatSkillTreeNodeSO[] nodes = card.linkedNodes;
        if (nodes == null || nodes.Length == 0)
            return;

        for (int i = 0; i < nodes.Length; i++)
        {
            CombatSkillTreeNodeSO node = nodes[i];
            if (node == null || !collection.IsNodeUnlocked(node))
                continue;

            CollectNodeRuntimeEffects(node, tags, entries);
        }
    }

    private static void CollectNodeRuntimeEffects(
        CombatSkillTreeNodeSO node,
        HashSet<string> tags,
        HashSet<CombatEntrySO> entries)
    {
        if (node == null)
            return;

        AddTags(node.passiveRuntimeTags, tags);

        CombatBranchOptionSO[] options = node.unlockedBranchOptions;
        if (options == null)
            return;

        for (int i = 0; i < options.Length; i++)
        {
            CombatBranchOptionSO option = options[i];
            if (option == null)
                continue;

            AddTags(option.grantedRuntimeTags, tags);
        }
    }

    private static CombatSkillSO ResolveFirstSkill(CombatSkillTreeNodeSO node)
    {
        CombatSkillSO[] skills = node != null ? node.unlockedSkills : null;
        if (skills == null)
            return null;

        for (int i = 0; i < skills.Length; i++)
        {
            if (skills[i] != null)
                return skills[i];
        }

        return null;
    }

    private static CombatComboSO ResolveFirstCombo(CombatSkillTreeNodeSO node)
    {
        CombatComboSO[] combos = node != null ? node.unlockedLightCombos : null;
        if (combos == null)
            return null;

        for (int i = 0; i < combos.Length; i++)
        {
            if (combos[i] != null)
                return combos[i];
        }

        return null;
    }

    private static void AddTags(string[] source, HashSet<string> output)
    {
        if (source == null || output == null)
            return;

        for (int i = 0; i < source.Length; i++)
        {
            string tag = AbilityCardIdUtility.NormalizeId(source[i]);
            if (!string.IsNullOrEmpty(tag))
                output.Add(tag);
        }
    }

}
