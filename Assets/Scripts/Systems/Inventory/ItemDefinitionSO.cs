using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Game/Items/Item Definition")]
public class ItemDefinitionSO : ScriptableObject
{
    [Header("Identity")]
    public string itemId = "Item";
    public string displayName = "Item";
    [TextArea(2, 4)] public string summary;
    [TextArea(4, 16)] public string detailedDescription;
    public Sprite icon;

    [Header("Quality")]
    [Min(0)] public int qualityId;

    [Header("Inventory Rules")]
    public ItemCategory category = ItemCategory.Misc;
    public bool canUseFromInventory;
    public bool keepAfterUse;
    public bool canDiscard = true;
    [Min(1)] public int maxStackSize = 99;
    public bool isUnique;

    [Header("Accessory")]
    public ActorStatModifierDefinition[] combatStatModifiers;
    public CombatEntrySO[] combatEntries;

    public virtual bool CanUse(InventoryService inventory, out string reason)
    {
        if (inventory == null)
        {
            reason = Localize("inventory.service_unavailable", "Inventory service is unavailable.");
            return false;
        }

        if (!canUseFromInventory)
        {
            reason = Localize("inventory.cannot_use", "Item cannot be used from the inventory.");
            return false;
        }

        reason = string.Empty;
        return true;
    }

    public virtual bool TryUse(InventoryService inventory, out string reason)
    {
        reason = Localize("inventory.no_use_effect", "Item has no use effect.");
        return false;
    }

    public virtual bool CanDiscard(InventoryService inventory, out string reason)
    {
        if (inventory == null)
        {
            reason = Localize("inventory.service_unavailable", "Inventory service is unavailable.");
            return false;
        }

        if (!canDiscard)
        {
            reason = Localize("inventory.cannot_discard", "Item cannot be discarded.");
            return false;
        }

        reason = string.Empty;
        return true;
    }

    public string GetDisplayName()
    {
        string fallback = !string.IsNullOrWhiteSpace(displayName)
            ? displayName.Trim()
            : !string.IsNullOrWhiteSpace(itemId)
                ? itemId.Trim()
                : name;
        return GetLocalizedValue("name", fallback);
    }

    public string GetSummary()
    {
        string fallback = string.IsNullOrWhiteSpace(summary) ? string.Empty : summary.Trim();
        return GetLocalizedValue("summary", fallback);
    }

    public string GetDetailedDescription()
    {
        string fallback = string.IsNullOrWhiteSpace(detailedDescription) ? string.Empty : detailedDescription.Trim();
        return GetLocalizedValue("description", fallback);
    }

    protected static string Localize(string key, string fallback)
    {
        if (!Application.isPlaying)
            return fallback;

        return GameLocalizationService.Instance.Get(key, fallback);
    }

    protected static string LocalizeFormat(string key, string fallback, params object[] args)
    {
        if (!Application.isPlaying)
            return string.Format(fallback, args ?? Array.Empty<object>());

        return GameLocalizationService.Instance.Format(key, fallback, args);
    }

    private string GetLocalizedValue(string suffix, string fallback)
    {
        if (!Application.isPlaying)
            return fallback;

        string normalizedItemId = InventoryService.NormalizeId(itemId);
        if (string.IsNullOrEmpty(normalizedItemId))
            return fallback;

        return GameLocalizationService.Instance.Get($"item.{normalizedItemId}.{suffix}", fallback);
    }
}
