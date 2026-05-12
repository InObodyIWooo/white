using UnityEngine;

[CreateAssetMenu(menuName = "Game/Combat/Ability Cards/Card")]
public sealed class AbilityCardDefinitionSO : ScriptableObject
{
    [Header("Identity")]
    public string cardId = "AbilityCard";
    public string displayName = "Ability Card";
    [TextArea(2, 4)] public string description;

    [Header("Card Type")]
    public AbilityCardKind kind = AbilityCardKind.Skill;

    [Header("Linked Nodes")]
    [Tooltip("Ordered by progression. Later nodes represent later stages for the same card.")]
    public CombatSkillTreeNodeSO[] linkedNodes;

    [Header("Derived Cards")]
    [Tooltip("Only used by Skill / Combo cards. Derive cards shown here are the only compatible child cards.")]
    public AbilityCardDefinitionSO[] deriveCards;

    [Header("Affixes")]
    [Min(0)] public int affixSlotCount = 1;
    public CombatEntrySO[] baseEntries;
    public CombatEntrySO[] availableEntries;

    [Header("Visuals")]
    public Sprite icon;
    public Sprite cardSprite;
    public Sprite backSprite;
    public RuntimeAnimatorController revealAnimatorController;

    public string CardId => AbilityCardIdUtility.NormalizeId(cardId);
    public string DisplayName => GetLocalizedText("name", string.IsNullOrWhiteSpace(displayName) ? name : displayName.Trim());
    public string Description => GetLocalizedText("description", string.IsNullOrWhiteSpace(description) ? string.Empty : description.Trim());

    public bool HasLinkedNodes => linkedNodes != null && linkedNodes.Length > 0;

    public bool ContainsDeriveCard(AbilityCardDefinitionSO deriveCard)
    {
        if (deriveCard == null || deriveCards == null)
            return false;

        for (int i = 0; i < deriveCards.Length; i++)
        {
            if (deriveCards[i] == deriveCard)
                return true;
        }

        return false;
    }

    private void OnValidate()
    {
        if (string.IsNullOrWhiteSpace(cardId))
            cardId = name;
        if (string.IsNullOrWhiteSpace(displayName))
            displayName = name;
    }

    private string GetLocalizedText(string suffix, string fallback)
    {
        if (!Application.isPlaying)
            return fallback;

        string normalizedCardId = CardId;
        if (string.IsNullOrEmpty(normalizedCardId))
            return fallback;

        return GameLocalizationService.Instance.Get($"ability_card.{normalizedCardId}.{suffix}", fallback);
    }
}
