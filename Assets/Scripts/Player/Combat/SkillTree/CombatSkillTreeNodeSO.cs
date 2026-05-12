using UnityEngine;

[CreateAssetMenu(menuName = "Game/Combat/Skill Tree/Node")]
public sealed class CombatSkillTreeNodeSO : ScriptableObject
{
    [Header("Identity")]
    public string nodeId = "Node";
    public string displayName = "Node";
    [TextArea(2, 4)] public string description;

    [Header("Unlock Rules")]
    public bool defaultUnlocked;
    public bool defaultEquipped;
    public CombatSkillTreeNodeSO[] prerequisites;
    [Tooltip("Leave empty if the node only depends on prerequisite nodes.")]
    public string requiredPermitId;

    [Header("Unlock Payload")]
    public CombatSkillSO[] unlockedSkills;
    public CombatComboSO[] unlockedLightCombos;
    public string[] passiveRuntimeTags;
    public CombatBranchOptionSO[] unlockedBranchOptions;

    public string GetDisplayName()
    {
        string fallback = !string.IsNullOrWhiteSpace(displayName)
            ? displayName.Trim()
            : !string.IsNullOrWhiteSpace(nodeId)
                ? nodeId.Trim()
                : name;
        return GetLocalizedText("name", fallback);
    }

    public string GetDescription()
    {
        string fallback = string.IsNullOrWhiteSpace(description) ? string.Empty : description.Trim();
        return GetLocalizedText("description", fallback);
    }

    private string GetLocalizedText(string suffix, string fallback)
    {
        if (!Application.isPlaying)
            return fallback;

        string normalizedNodeId = string.IsNullOrWhiteSpace(nodeId) ? string.Empty : nodeId.Trim();
        if (string.IsNullOrEmpty(normalizedNodeId))
            return fallback;

        return GameLocalizationService.Instance.Get($"skill_node.{normalizedNodeId}.{suffix}", fallback);
    }
}
