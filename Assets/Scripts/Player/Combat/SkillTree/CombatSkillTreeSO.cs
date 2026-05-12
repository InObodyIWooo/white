using UnityEngine;

[CreateAssetMenu(menuName = "Game/Combat/Skill Tree/Tree")]
public sealed class CombatSkillTreeSO : ScriptableObject
{
    [Header("Identity")]
    public string treeId = "CombatTree";
    public string displayName = "Combat Skill Tree";
    [TextArea(2, 4)] public string description;

    [Header("Always Unlocked")]
    public CombatSkillSO[] alwaysUnlockedSkills;
    public CombatComboSO[] alwaysUnlockedLightCombos;
    public string[] alwaysActiveRuntimeTags;
    public CombatBranchOptionSO[] alwaysUnlockedBranchOptions;

    [Header("Nodes")]
    public CombatSkillTreeNodeSO[] nodes;
}
