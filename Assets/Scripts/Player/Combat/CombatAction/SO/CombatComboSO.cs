using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Game/Combat/CombatCombo")]
public sealed class CombatComboSO : ScriptableObject
{
    public CombatActionSO[] actions;

    [Header("Hold Repeat")]
    public bool allowHoldRepeat = false;
    [Min(0f)] public float holdRepeatInitialDelay = 0.2f;
    [Min(0.01f)] public float holdRepeatInterval = 0.12f;

    [Header("Action Graph Transitions")]
    public CombatComboGraphTransitionSet[] graphTransitions;
    [Min(0f)] public float chainBufferTime = 0.12f;

    public string GetDisplayName()
    {
        string fallback = name;
        if (!Application.isPlaying)
            return fallback;

        string normalizedName = string.IsNullOrWhiteSpace(name) ? string.Empty : name.Trim();
        if (string.IsNullOrEmpty(normalizedName))
            return fallback;

        fallback = CombatLocalizationFallbacks.ResolveComboName(normalizedName, fallback);
        return GameLocalizationService.Instance.Get($"combo.{normalizedName}.name", fallback);
    }

    public bool TryCollectGraphTransitions(int fromIndex, System.Collections.Generic.List<ActionTransitionSO> output)
    {
        if (output == null)
            return false;

        output.Clear();
        if (graphTransitions == null || graphTransitions.Length == 0)
            return false;

        for (int i = 0; i < graphTransitions.Length; i++)
        {
            CombatComboGraphTransitionSet set = graphTransitions[i];
            if (set == null || set.transitions == null || set.transitions.Length == 0)
                continue;
            if (set.fromIndex != -1 && set.fromIndex != fromIndex)
                continue;

            for (int t = 0; t < set.transitions.Length; t++)
            {
                ActionTransitionSO transition = set.transitions[t];
                if (transition != null)
                    output.Add(transition);
            }
        }

        return output.Count > 0;
    }

    public void CollectBaseEntryBindings(System.Collections.Generic.List<CombatBoundEntry> output)
    {
        if (output == null)
            return;

        CollectBaseEntryBindingsRecursive(this, output, new HashSet<CombatComboSO>(), new HashSet<ActionNodeSO>());
    }

    public void CollectAvailableEntryBindings(
        System.Collections.Generic.List<CombatBoundEntry> output,
        CombatSkillSO ownerSkill = null)
    {
        if (output == null)
            return;

        CollectAvailableEntryBindingsRecursive(this, ownerSkill, output, new HashSet<CombatComboSO>(), new HashSet<ActionNodeSO>());
    }

    public bool ContainsActionInGraph(CombatActionSO action)
    {
        if (action == null)
            return false;

        return ContainsActionRecursive(this, action, new HashSet<CombatComboSO>(), new HashSet<ActionNodeSO>());
    }

    private static void CollectBaseEntryBindingsRecursive(
        CombatComboSO combo,
        List<CombatBoundEntry> output,
        HashSet<CombatComboSO> visitedCombos,
        HashSet<ActionNodeSO> visitedNodes)
    {
        if (combo == null || output == null || visitedCombos == null || !visitedCombos.Add(combo))
            return;

        if (combo.actions != null)
        {
            for (int i = 0; i < combo.actions.Length; i++)
                combo.actions[i]?.CollectBaseEntryBindings(output);
        }

        CollectTransitionTargetBaseBindings(combo.graphTransitions, output, visitedCombos, visitedNodes);
    }

    private static void CollectTransitionTargetBaseBindings(
        CombatComboGraphTransitionSet[] transitionSets,
        List<CombatBoundEntry> output,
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
                CollectNodeBaseEntryBindings(set.transitions[t] != null ? set.transitions[t].targetNode : null, output, visitedCombos, visitedNodes);
        }
    }

    private static void CollectNodeBaseEntryBindings(
        ActionNodeSO node,
        List<CombatBoundEntry> output,
        HashSet<CombatComboSO> visitedCombos,
        HashSet<ActionNodeSO> visitedNodes)
    {
        if (node == null || output == null || visitedNodes == null || !visitedNodes.Add(node))
            return;

        node.action?.CollectBaseEntryBindings(output);
        CollectBaseEntryBindingsRecursive(node.combo, output, visitedCombos, visitedNodes);

        if (node.transitions == null)
            return;

        for (int i = 0; i < node.transitions.Length; i++)
            CollectNodeBaseEntryBindings(node.transitions[i] != null ? node.transitions[i].targetNode : null, output, visitedCombos, visitedNodes);
    }

    private static void CollectAvailableEntryBindingsRecursive(
        CombatComboSO combo,
        CombatSkillSO ownerSkill,
        List<CombatBoundEntry> output,
        HashSet<CombatComboSO> visitedCombos,
        HashSet<ActionNodeSO> visitedNodes)
    {
        if (combo == null || output == null || visitedCombos == null || !visitedCombos.Add(combo))
            return;

        if (combo.actions != null)
        {
            for (int i = 0; i < combo.actions.Length; i++)
                combo.actions[i]?.CollectAvailableEntryBindings(output, ownerSkill, combo);
        }

        CollectTransitionTargetAvailableBindings(combo.graphTransitions, ownerSkill, output, visitedCombos, visitedNodes);
    }

    private static void CollectTransitionTargetAvailableBindings(
        CombatComboGraphTransitionSet[] transitionSets,
        CombatSkillSO ownerSkill,
        List<CombatBoundEntry> output,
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
                CollectNodeAvailableEntryBindings(set.transitions[t] != null ? set.transitions[t].targetNode : null, ownerSkill, output, visitedCombos, visitedNodes);
        }
    }

    private static void CollectNodeAvailableEntryBindings(
        ActionNodeSO node,
        CombatSkillSO ownerSkill,
        List<CombatBoundEntry> output,
        HashSet<CombatComboSO> visitedCombos,
        HashSet<ActionNodeSO> visitedNodes)
    {
        if (node == null || output == null || visitedNodes == null || !visitedNodes.Add(node))
            return;

        // Standalone derived action nodes are not always backed by an active combo at runtime,
        // so bind them by action only to keep their entries effective after branch transitions.
        node.action?.CollectAvailableEntryBindings(output, ownerSkill, ownerCombo: null);
        CollectAvailableEntryBindingsRecursive(node.combo, ownerSkill, output, visitedCombos, visitedNodes);

        if (node.transitions == null)
            return;

        for (int i = 0; i < node.transitions.Length; i++)
            CollectNodeAvailableEntryBindings(node.transitions[i] != null ? node.transitions[i].targetNode : null, ownerSkill, output, visitedCombos, visitedNodes);
    }

    private static bool ContainsActionRecursive(
        CombatComboSO combo,
        CombatActionSO action,
        HashSet<CombatComboSO> visitedCombos,
        HashSet<ActionNodeSO> visitedNodes)
    {
        if (combo == null || action == null || visitedCombos == null || !visitedCombos.Add(combo))
            return false;

        if (combo.actions != null)
        {
            for (int i = 0; i < combo.actions.Length; i++)
            {
                if (combo.actions[i] == action)
                    return true;
            }
        }

        return TransitionTargetsContainAction(combo.graphTransitions, action, visitedCombos, visitedNodes);
    }

    private static bool TransitionTargetsContainAction(
        CombatComboGraphTransitionSet[] transitionSets,
        CombatActionSO action,
        HashSet<CombatComboSO> visitedCombos,
        HashSet<ActionNodeSO> visitedNodes)
    {
        if (transitionSets == null || action == null)
            return false;

        for (int i = 0; i < transitionSets.Length; i++)
        {
            CombatComboGraphTransitionSet set = transitionSets[i];
            if (set == null || set.transitions == null)
                continue;

            for (int t = 0; t < set.transitions.Length; t++)
            {
                if (NodeContainsAction(set.transitions[t] != null ? set.transitions[t].targetNode : null, action, visitedCombos, visitedNodes))
                    return true;
            }
        }

        return false;
    }

    private static bool NodeContainsAction(
        ActionNodeSO node,
        CombatActionSO action,
        HashSet<CombatComboSO> visitedCombos,
        HashSet<ActionNodeSO> visitedNodes)
    {
        if (node == null || action == null || visitedNodes == null || !visitedNodes.Add(node))
            return false;

        if (node.action == action)
            return true;
        if (ContainsActionRecursive(node.combo, action, visitedCombos, visitedNodes))
            return true;

        if (node.transitions == null)
            return false;

        for (int i = 0; i < node.transitions.Length; i++)
        {
            if (NodeContainsAction(node.transitions[i] != null ? node.transitions[i].targetNode : null, action, visitedCombos, visitedNodes))
                return true;
        }

        return false;
    }
}

[System.Serializable]
public sealed class CombatComboGraphTransitionSet
{
    [Tooltip("Transition source combo index. -1 means any index.")]
    public int fromIndex = -1;
    public ActionTransitionSO[] transitions;
}
