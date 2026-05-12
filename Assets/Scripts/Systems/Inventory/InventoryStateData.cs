using System;
using System.Collections.Generic;

[Serializable]
public sealed class InventoryStateData
{
    public List<InventoryItemState> items = new();
}
