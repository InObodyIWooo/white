using UnityEngine;

[CreateAssetMenu(menuName = "Game/Combat/CombatSkill")]
public sealed class CombatSkillSO : ScriptableObject
{
    public string skillId = "Skill";
    [TextArea(2, 4)] public string description;

    [Header("Start Action")]
    public CombatActionSO action;

    [Header("Optional Combo")]
    public CombatComboSO combo;

    [Header("Action Graph")]
    public ActionNodeSO starterNode;
    public ActionNodeSO groundAttackStarterNode;
    public ActionNodeSO airAttackStarterNode;
    public SkillFeatureSO[] features;

    [Header("Attack Override (Optional)")]
    public CombatComboSO groundAttackCombo;
    public CombatComboSO airAttackCombo;
    public int attackOverridePriority = 0;

    public bool HasActionGraphStarter => starterNode != null || groundAttackStarterNode != null || airAttackStarterNode != null;

    public string GetDisplayName()
    {
        string fallback = !string.IsNullOrWhiteSpace(skillId) ? skillId.Trim() : name;
        if (!Application.isPlaying)
            return fallback;

        string normalizedSkillId = string.IsNullOrWhiteSpace(skillId) ? string.Empty : skillId.Trim();
        if (string.IsNullOrEmpty(normalizedSkillId))
            return fallback;

        fallback = CombatLocalizationFallbacks.ResolveSkillName(normalizedSkillId, fallback);
        return GameLocalizationService.Instance.Get($"skill.{normalizedSkillId}.name", fallback);
    }

    public string GetDescription()
    {
        string fallback = string.IsNullOrWhiteSpace(description) ? string.Empty : description.Trim();
        if (!Application.isPlaying)
            return fallback;

        string normalizedSkillId = string.IsNullOrWhiteSpace(skillId) ? string.Empty : skillId.Trim();
        if (string.IsNullOrEmpty(normalizedSkillId))
            return fallback;

        fallback = CombatLocalizationFallbacks.ResolveSkillDescription(normalizedSkillId, fallback);
        return GameLocalizationService.Instance.Get($"skill.{normalizedSkillId}.description", fallback);
    }

    public ActionNodeSO ResolveStarterNode(bool inAir)
    {
        if (inAir && airAttackStarterNode != null)
            return airAttackStarterNode;
        if (!inAir && groundAttackStarterNode != null)
            return groundAttackStarterNode;
        return starterNode;
    }

    public void CollectBaseEntryBindings(System.Collections.Generic.List<CombatBoundEntry> output)
    {
        if (output == null)
            return;

        action?.CollectBaseEntryBindings(output);
        combo?.CollectBaseEntryBindings(output);
        groundAttackCombo?.CollectBaseEntryBindings(output);
        airAttackCombo?.CollectBaseEntryBindings(output);
    }

    public void CollectAvailableEntryBindings(System.Collections.Generic.List<CombatBoundEntry> output)
    {
        if (output == null)
            return;

        action?.CollectAvailableEntryBindings(output, this, null);
        combo?.CollectAvailableEntryBindings(output, this);
        groundAttackCombo?.CollectAvailableEntryBindings(output, this);
        airAttackCombo?.CollectAvailableEntryBindings(output, this);
    }
}
