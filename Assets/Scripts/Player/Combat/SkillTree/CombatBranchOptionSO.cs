using UnityEngine;

[CreateAssetMenu(menuName = "Game/Combat/Skill Tree/Branch Option")]
public sealed class CombatBranchOptionSO : ScriptableObject
{
    [Header("Identity")]
    public string optionId = "BranchOption";
    public string displayName = "Branch Option";
    [TextArea(2, 4)] public string description;

    [Header("Equip Rules")]
    [Tooltip("Options with the same non-empty group id are mutually exclusive.")]
    public string exclusiveGroupId;

    [Header("Equip Payload")]
    public string[] grantedRuntimeTags;
    public CombatActionSO[] grantedActions;
    public CombatSkillSO[] grantedSkills;
    public CombatComboSO[] grantedLightCombos;
    public ActionNodeSO[] grantedActionGraphNodes;

    public string GetDisplayName()
    {
        string fallback = !string.IsNullOrWhiteSpace(displayName)
            ? displayName.Trim()
            : !string.IsNullOrWhiteSpace(optionId)
                ? optionId.Trim()
                : name;
        if (Application.isPlaying)
            fallback = CombatLocalizationFallbacks.ResolveBranchName(optionId, fallback);
        return GetLocalizedText("name", fallback);
    }

    public string GetDescription()
    {
        string fallback = string.IsNullOrWhiteSpace(description) ? string.Empty : description.Trim();
        if (Application.isPlaying)
            fallback = CombatLocalizationFallbacks.ResolveBranchDescription(optionId, fallback);
        return GetLocalizedText("description", fallback);
    }

    private string GetLocalizedText(string suffix, string fallback)
    {
        if (!Application.isPlaying)
            return fallback;

        string normalizedOptionId = string.IsNullOrWhiteSpace(optionId) ? string.Empty : optionId.Trim();
        if (string.IsNullOrEmpty(normalizedOptionId))
            return fallback;

        return GameLocalizationService.Instance.Get($"branch_option.{normalizedOptionId}.{suffix}", fallback);
    }
}
