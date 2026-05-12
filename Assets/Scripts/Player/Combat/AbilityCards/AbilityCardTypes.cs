using System;
using System.Collections.Generic;

public enum AbilityCardKind
{
    Skill = 0,
    Combo = 1,
    Derive = 2
}

public enum AbilityCardRarity
{
    Common = 0,
    Magic = 1,
    Rare = 2,
    Epic = 3,
    Legendary = 4
}

public enum AbilityCardSlotType
{
    Combo = 0,
    Skill1 = 1,
    Skill2 = 2
}

public enum AbilityCardCollectionState
{
    Locked = 0,
    Discovered = 1,
    Unlocked = 2
}

public enum AbilityCardRevealMode
{
    None = 0,
    PlayOnBind = 1,
    WaitForClick = 2
}

public enum AbilityCardViewInitializationMode
{
    Default = 0,
    FrontOnly = 1
}

public enum AbilityCardPickerMode
{
    Loadout = 0,
    Reward = 1,
    AffixTarget = 2,
    Custom = 3
}

public enum AbilityCardAffixPanelMode
{
    Browse = 0,
    Add = 1,
    Replace = 2
}

public enum AbilityCardAffixBrowseMode
{
    Collection = 0,
    Equipped = 1
}

public enum AbilityCardAffixBindingScopeKind
{
    Card = 0,
    Action = 1,
    Phase = 2
}

public enum AbilityCardAffixDisplayState
{
    Unknown = 0,
    Known = 1,
    Equipped = 2,
    Incoming = 3,
    Preview = 4
}

[Serializable]
public sealed class AbilityCardAffixPoolEntry
{
    public string affixId = string.Empty;
    public CombatEntrySO entry;
    public int weight = 1;
    public List<string> sourceCardIds = new();

    public string AffixId => AbilityCardIdUtility.NormalizeId(affixId);

    public void AddSourceCard(string cardId)
    {
        string normalized = AbilityCardIdUtility.NormalizeId(cardId);
        if (string.IsNullOrEmpty(normalized))
            return;

        if (sourceCardIds == null)
            sourceCardIds = new List<string>();

        if (!sourceCardIds.Contains(normalized))
            sourceCardIds.Add(normalized);
    }
}

[Serializable]
public sealed class AbilityCardCollectionStateData
{
    public List<string> discoveredCardIds = new();
    public List<AbilityCardAffixDiscoveryStateData> discoveredAffixes = new();
}

[Serializable]
public sealed class AbilityCardLoadoutStateData
{
    public string equippedComboCardId = string.Empty;
    public string equippedSkillCard1Id = string.Empty;
    public string equippedSkillCard2Id = string.Empty;
    public List<string> equippedComboDeriveCardIds = new();
    public List<string> equippedSkill1DeriveCardIds = new();
    public List<string> equippedSkill2DeriveCardIds = new();
}

public static class AbilityCardIdUtility
{
    public static string NormalizeId(string raw)
    {
        return string.IsNullOrWhiteSpace(raw) ? string.Empty : raw.Trim();
    }
}
