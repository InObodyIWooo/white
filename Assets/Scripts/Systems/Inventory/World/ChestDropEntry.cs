using System;
using UnityEngine;

[Serializable]
public sealed class ChestDropEntry
{
    public ItemDefinitionSO item;
    [Min(1)] public int quantity = 1;
    [Tooltip("If enabled, this entry will not spawn when the inventory already contains the item.")]
    public bool skipIfAlreadyOwned;
    public bool enabled = true;

    public bool IsValid()
    {
        return enabled && item != null && quantity > 0;
    }
}
