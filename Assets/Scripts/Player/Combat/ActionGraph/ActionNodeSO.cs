using UnityEngine;

[CreateAssetMenu(menuName = "Game/Combat/Action Graph/Node")]
public sealed class ActionNodeSO : ScriptableObject
{
    [Header("Identity")]
    public string nodeId = "Node";
    [TextArea(2, 4)] public string description;

    [Header("Action")]
    public CombatActionSO action;
    public CombatComboSO combo;
    [Min(-1)] public int comboEntryIndex = -1;
    public ActionTransitionSO[] transitions;

    [Header("Starter (Authoring)")]
    public bool consumeStarterCommand = true;
    public CombatInputDirection starterDirection = CombatInputDirection.Any;

    [Header("Runtime (Auto Injected)")]
    [HideInInspector] public bool isStarter;
    [HideInInspector] public ActionCommandType starterCommand = ActionCommandType.Attack;
    [HideInInspector] public CombatSkillSlot starterSlot = CombatSkillSlot.None;
    [HideInInspector] public int starterPriority = 0;
    [HideInInspector] public bool allowStarterInCombat;
    [HideInInspector] public bool useStarterConditionOverride;
    [HideInInspector] public CombatActionCondition starterCondition = CombatActionCondition.Any;
    [HideInInspector] public CombatSkillSO ownerSkill;

    public CombatActionCondition ResolveStarterCondition()
    {
        if (useStarterConditionOverride)
            return starterCondition;

        if (combo != null && combo.actions != null && combo.actions.Length > 0)
        {
            if (comboEntryIndex >= 0 && comboEntryIndex < combo.actions.Length)
            {
                CombatActionSO entryAction = combo.actions[comboEntryIndex];
                if (entryAction != null)
                    return entryAction.condition;
            }

            // Combo entry can be selected by runtime logic; keep starter gating permissive here.
            return CombatActionCondition.Any;
        }

        return action != null ? action.condition : CombatActionCondition.Any;
    }
}
