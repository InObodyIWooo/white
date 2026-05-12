using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerEquipmentController : MonoBehaviour
{
    private const string EquipmentStatSourceId = "equipment";
    private const string EquipmentGlobalStatSourceId = "equipment_global_stats";
    private const string EquipmentEntrySourceId = "equipment_entries";

    [SerializeField] private PlayerController playerController;
    [SerializeField] private PlayerStatController statController;
    [SerializeField] private CombatEntryController entryController;
    [SerializeField] private List<EquippedAccessoryState> equippedAccessories = new();

    public event Action EquipmentChanged;

    public IReadOnlyList<EquippedAccessoryState> EquippedAccessories => equippedAccessories;

    public void Initialize(PlayerController owner, PlayerStatController stats, CombatEntryController entries = null)
    {
        if (owner != null)
            playerController = owner;
        if (stats != null)
            statController = stats;
        if (entries != null)
            entryController = entries;

        ApplyState(notifyStateChanged: false);
    }

    public void SetControllers(PlayerController owner, PlayerStatController stats, CombatEntryController entries = null)
    {
        bool changed = false;

        if (playerController != owner)
        {
            playerController = owner;
            changed = true;
        }

        if (statController != stats)
        {
            statController = stats;
            changed = true;
        }

        if (entries != null && entryController != entries)
        {
            entryController = entries;
            changed = true;
        }

        if (changed)
            ApplyState(notifyStateChanged: true);
    }

    public bool HasEquippedItem(string slotId)
    {
        return FindEquippedState(slotId) != null;
    }

    public bool ContainsEquippedItemId(string itemId, string ignoreSlotId = null)
    {
        string normalizedItemId = InventoryService.NormalizeId(itemId);
        string normalizedIgnoreSlotId = InventoryService.NormalizeId(ignoreSlotId);
        if (string.IsNullOrEmpty(normalizedItemId) || equippedAccessories == null)
            return false;

        for (int i = 0; i < equippedAccessories.Count; i++)
        {
            EquippedAccessoryState state = equippedAccessories[i];
            if (state == null)
                continue;

            if (!string.IsNullOrEmpty(normalizedIgnoreSlotId) &&
                string.Equals(InventoryService.NormalizeId(state.slotId), normalizedIgnoreSlotId, StringComparison.Ordinal))
            {
                continue;
            }

            if (string.Equals(InventoryService.NormalizeId(state.itemId), normalizedItemId, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    public string GetEquippedItemId(string slotId)
    {
        EquippedAccessoryState state = FindEquippedState(slotId);
        return state != null ? InventoryService.NormalizeId(state.itemId) : string.Empty;
    }

    public ItemDefinitionSO GetEquippedItemDefinition(string slotId)
    {
        string itemId = GetEquippedItemId(slotId);
        if (string.IsNullOrEmpty(itemId))
            return null;

        InventoryService inventory = InventoryService.Instance;
        return inventory != null ? inventory.GetItemDefinition(itemId) : null;
    }

    public bool CanEquipDefinition(ItemDefinitionSO definition, out string reason)
    {
        if (definition == null)
        {
            reason = "Item definition is missing.";
            return false;
        }

        if (definition.category != ItemCategory.Accessory)
        {
            reason = "Item is not an accessory.";
            return false;
        }

        reason = string.Empty;
        return true;
    }

    public bool TryEquipFromInventory(string stackId, string slotId, out string reason)
    {
        string normalizedSlotId = InventoryService.NormalizeId(slotId);
        if (string.IsNullOrEmpty(normalizedSlotId))
        {
            reason = "Accessory slot id is invalid.";
            return false;
        }

        InventoryService inventory = InventoryService.Instance;
        if (inventory == null)
        {
            reason = "Inventory service is unavailable.";
            return false;
        }

        if (!inventory.TryPeekStackDefinition(stackId, out ItemDefinitionSO definition, out reason))
            return false;

        if (!CanEquipDefinition(definition, out reason))
            return false;

        string previousItemId = GetEquippedItemId(normalizedSlotId);
        if (!inventory.TryTakeOneFromStack(stackId, out ItemDefinitionSO removedDefinition, out reason))
            return false;

        if (!string.IsNullOrEmpty(previousItemId))
        {
            ItemDefinitionSO previousDefinition = inventory.GetItemDefinition(previousItemId);
            if (previousDefinition != null && !inventory.TryAddItem(previousDefinition, 1, this, normalizedSlotId))
            {
                inventory.TryAddItem(removedDefinition, 1, this, normalizedSlotId);
                reason = "Failed to return currently equipped accessory to inventory.";
                return false;
            }
        }

        SetEquippedItemId(normalizedSlotId, removedDefinition.itemId);
        ApplyState(notifyStateChanged: true);
        reason = string.Empty;
        return true;
    }

    public bool TryUnequipToInventory(string slotId, out string reason)
    {
        string normalizedSlotId = InventoryService.NormalizeId(slotId);
        if (string.IsNullOrEmpty(normalizedSlotId))
        {
            reason = "Accessory slot id is invalid.";
            return false;
        }

        EquippedAccessoryState state = FindEquippedState(normalizedSlotId);
        if (state == null)
        {
            reason = "Accessory slot is already empty.";
            return false;
        }

        InventoryService inventory = InventoryService.Instance;
        if (inventory == null)
        {
            reason = "Inventory service is unavailable.";
            return false;
        }

        ItemDefinitionSO definition = inventory.GetItemDefinition(state.itemId);
        if (definition == null || !inventory.TryAddItem(definition, 1, this, normalizedSlotId))
        {
            reason = "Failed to return accessory to inventory.";
            return false;
        }

        equippedAccessories.Remove(state);
        ApplyState(notifyStateChanged: true);
        reason = string.Empty;
        return true;
    }

    public void RefreshAppliedStats()
    {
        PublishEquipmentStatSource();
    }

    public string ExportStateJson(bool prettyPrint = false)
    {
        var data = new PlayerEquipmentStateData
        {
            equippedAccessories = CloneStateList(equippedAccessories)
        };
        return JsonUtility.ToJson(data, prettyPrint);
    }

    public bool ImportStateJson(string json, bool notifyStateChanged = true)
    {
        PlayerEquipmentStateData data = string.IsNullOrWhiteSpace(json)
            ? new PlayerEquipmentStateData()
            : JsonUtility.FromJson<PlayerEquipmentStateData>(json);

        equippedAccessories = data != null && data.equippedAccessories != null
            ? CloneStateList(data.equippedAccessories)
            : new List<EquippedAccessoryState>();

        ApplyState(notifyStateChanged);
        return true;
    }

    private void ApplyState(bool notifyStateChanged)
    {
        SanitizeStates();
        PublishEquipmentStatSource();

        if (notifyStateChanged)
            EquipmentChanged?.Invoke();
    }

    private void SanitizeStates()
    {
        if (equippedAccessories == null)
            equippedAccessories = new List<EquippedAccessoryState>();

        var seenSlotIds = new HashSet<string>(StringComparer.Ordinal);
        int nextFallbackSlotIndex = 0;
        for (int i = equippedAccessories.Count - 1; i >= 0; i--)
        {
            EquippedAccessoryState state = equippedAccessories[i];
            if (state == null)
            {
                equippedAccessories.RemoveAt(i);
                continue;
            }

            state.itemId = InventoryService.NormalizeId(state.itemId);
            if (string.IsNullOrEmpty(state.itemId))
            {
                equippedAccessories.RemoveAt(i);
                continue;
            }

            string normalizedSlotId = NormalizeAccessorySlotId(state.slotId, seenSlotIds, ref nextFallbackSlotIndex);
            if (string.IsNullOrEmpty(normalizedSlotId))
            {
                equippedAccessories.RemoveAt(i);
                continue;
            }

            state.slotId = normalizedSlotId;
        }
    }

    private void PublishEquipmentStatSource()
    {
        if (entryController == null && statController == null)
            return;

        InventoryService inventory = InventoryService.Instance;
        if (inventory == null || equippedAccessories == null || equippedAccessories.Count == 0)
        {
            statController?.RemoveModifierSource(EquipmentStatSourceId);
            entryController?.RemoveSource(EquipmentGlobalStatSourceId);
            entryController?.RemoveSource(EquipmentEntrySourceId);
            return;
        }

        var legacyModifiers = new List<ActorStatModifierDefinition>();
        var entries = new List<CombatEntrySO>();
        for (int i = 0; i < equippedAccessories.Count; i++)
        {
            EquippedAccessoryState state = equippedAccessories[i];
            if (state == null || string.IsNullOrEmpty(state.itemId))
                continue;

            ItemDefinitionSO definition = inventory.GetItemDefinition(state.itemId);
            if (definition == null || definition.category != ItemCategory.Accessory)
                continue;

            if (definition.combatStatModifiers != null)
            {
                for (int modifierIndex = 0; modifierIndex < definition.combatStatModifiers.Length; modifierIndex++)
                {
                    ActorStatModifierDefinition modifier = definition.combatStatModifiers[modifierIndex];
                    legacyModifiers.Add(modifier);
                }
            }

            if (definition.combatEntries != null)
            {
                for (int entryIndex = 0; entryIndex < definition.combatEntries.Length; entryIndex++)
                {
                    CombatEntrySO entry = definition.combatEntries[entryIndex];
                    if (entry != null)
                        entries.Add(entry);
                }
            }
        }

        if (entryController != null)
        {
            statController?.RemoveModifierSource(EquipmentStatSourceId);

            if (legacyModifiers.Count == 0)
                entryController.RemoveSource(EquipmentGlobalStatSourceId);
            else
                entryController.SetGlobalStatSource(EquipmentGlobalStatSourceId, legacyModifiers);

            if (entries.Count == 0)
                entryController.RemoveSource(EquipmentEntrySourceId);
            else
                entryController.SetEntrySource(EquipmentEntrySourceId, entries);
        }
        else
        {
            var modifiers = new List<ActorStatModifier>(legacyModifiers.Count);
            for (int i = 0; i < legacyModifiers.Count; i++)
            {
                ActorStatModifierDefinition modifier = legacyModifiers[i];
                modifiers.Add(new ActorStatModifier(modifier.statId, modifier.operation, modifier.value));
            }

            if (modifiers.Count == 0)
                statController?.RemoveModifierSource(EquipmentStatSourceId);
            else
                statController?.SetActorModifierSource(EquipmentStatSourceId, modifiers);
        }
    }

    private void SetEquippedItemId(string slotId, string itemId)
    {
        EquippedAccessoryState state = FindEquippedState(slotId);
        if (state == null)
        {
            equippedAccessories.Add(new EquippedAccessoryState
            {
                slotId = slotId,
                itemId = InventoryService.NormalizeId(itemId)
            });
            return;
        }

        state.itemId = InventoryService.NormalizeId(itemId);
    }

    private EquippedAccessoryState FindEquippedState(string slotId)
    {
        string normalized = InventoryService.NormalizeId(slotId);
        if (string.IsNullOrEmpty(normalized) || equippedAccessories == null)
            return null;

        for (int i = 0; i < equippedAccessories.Count; i++)
        {
            EquippedAccessoryState state = equippedAccessories[i];
            if (state != null && string.Equals(state.slotId, normalized, StringComparison.Ordinal))
                return state;
        }

        return null;
    }

    private static string NormalizeAccessorySlotId(string slotId, HashSet<string> seenSlotIds, ref int nextFallbackSlotIndex)
    {
        string normalized = InventoryService.NormalizeId(slotId);
        if (TryParseGeneratedAccessorySlotIndex(normalized, out int parsedIndex))
        {
            string generated = BuildAccessorySlotId(parsedIndex);
            if (seenSlotIds.Add(generated))
            {
                nextFallbackSlotIndex = Mathf.Max(nextFallbackSlotIndex, parsedIndex + 1);
                return generated;
            }
        }

        while (true)
        {
            string fallback = BuildAccessorySlotId(nextFallbackSlotIndex++);
            if (seenSlotIds.Add(fallback))
                return fallback;
        }
    }

    private static bool TryParseGeneratedAccessorySlotIndex(string slotId, out int slotIndex)
    {
        slotIndex = -1;
        if (string.IsNullOrEmpty(slotId))
            return false;

        const string prefix = "accessory_slot_";
        if (!slotId.StartsWith(prefix, StringComparison.Ordinal))
            return false;

        return int.TryParse(slotId.Substring(prefix.Length), out slotIndex) && slotIndex >= 0;
    }

    public static string BuildAccessorySlotId(int slotIndex)
    {
        return slotIndex >= 0 ? $"accessory_slot_{slotIndex}" : string.Empty;
    }

    private static List<EquippedAccessoryState> CloneStateList(List<EquippedAccessoryState> source)
    {
        var clone = new List<EquippedAccessoryState>();
        if (source == null)
            return clone;

        for (int i = 0; i < source.Count; i++)
        {
            EquippedAccessoryState state = source[i];
            if (state == null)
                continue;

            clone.Add(new EquippedAccessoryState
            {
                slotId = InventoryService.NormalizeId(state.slotId),
                itemId = InventoryService.NormalizeId(state.itemId)
            });
        }

        return clone;
    }
}
