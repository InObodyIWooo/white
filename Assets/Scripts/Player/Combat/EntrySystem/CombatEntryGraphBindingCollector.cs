using System.Collections.Generic;

public static class CombatEntryGraphBindingCollector
{
    public static void CollectBaseEntryBindings(ActionNodeSO root, List<CombatBoundEntry> output)
    {
        if (output == null)
            return;

        CollectBaseEntryBindingsRecursive(
            root,
            output,
            new HashSet<ActionNodeSO>(),
            new HashSet<CombatComboSO>());
    }

    public static void CollectAvailableEntryBindings(
        ActionNodeSO root,
        List<CombatBoundEntry> output,
        CombatSkillSO ownerSkill = null,
        CombatComboSO ownerCombo = null)
    {
        if (output == null)
            return;

        CollectAvailableEntryBindingsRecursive(
            root,
            output,
            ownerSkill,
            ownerCombo,
            new HashSet<ActionNodeSO>(),
            new HashSet<CombatComboSO>());
    }

    private static void CollectBaseEntryBindingsRecursive(
        ActionNodeSO node,
        List<CombatBoundEntry> output,
        HashSet<ActionNodeSO> visitedNodes,
        HashSet<CombatComboSO> visitedCombos)
    {
        if (node == null || output == null || visitedNodes == null || !visitedNodes.Add(node))
            return;

        node.action?.CollectBaseEntryBindings(output);
        CollectComboBaseEntryBindings(node.combo, output, visitedCombos);

        ActionTransitionSO[] transitions = node.transitions;
        if (transitions == null)
            return;

        for (int i = 0; i < transitions.Length; i++)
            CollectBaseEntryBindingsRecursive(transitions[i] != null ? transitions[i].targetNode : null, output, visitedNodes, visitedCombos);
    }

    private static void CollectAvailableEntryBindingsRecursive(
        ActionNodeSO node,
        List<CombatBoundEntry> output,
        CombatSkillSO ownerSkill,
        CombatComboSO ownerCombo,
        HashSet<ActionNodeSO> visitedNodes,
        HashSet<CombatComboSO> visitedCombos)
    {
        if (node == null || output == null || visitedNodes == null || !visitedNodes.Add(node))
            return;

        node.action?.CollectAvailableEntryBindings(output, ownerSkill, ownerCombo);
        CollectComboAvailableEntryBindings(node.combo, output, ownerSkill, visitedCombos);

        ActionTransitionSO[] transitions = node.transitions;
        if (transitions == null)
            return;

        for (int i = 0; i < transitions.Length; i++)
            CollectAvailableEntryBindingsRecursive(transitions[i] != null ? transitions[i].targetNode : null, output, ownerSkill, ownerCombo, visitedNodes, visitedCombos);
    }

    private static void CollectComboBaseEntryBindings(
        CombatComboSO combo,
        List<CombatBoundEntry> output,
        HashSet<CombatComboSO> visitedCombos)
    {
        if (combo == null || output == null || visitedCombos == null || !visitedCombos.Add(combo))
            return;

        combo.CollectBaseEntryBindings(output);
    }

    private static void CollectComboAvailableEntryBindings(
        CombatComboSO combo,
        List<CombatBoundEntry> output,
        CombatSkillSO ownerSkill,
        HashSet<CombatComboSO> visitedCombos)
    {
        if (combo == null || output == null || visitedCombos == null || !visitedCombos.Add(combo))
            return;

        combo.CollectAvailableEntryBindings(output, ownerSkill);
    }
}
