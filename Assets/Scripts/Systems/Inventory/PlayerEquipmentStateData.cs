using System;
using System.Collections.Generic;

[Serializable]
public sealed class PlayerEquipmentStateData
{
    public List<EquippedAccessoryState> equippedAccessories = new();
}

[Serializable]
public sealed class EquippedAccessoryState
{
    public string slotId = string.Empty;
    public string itemId = string.Empty;
}
