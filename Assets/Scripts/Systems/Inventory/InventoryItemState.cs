using System;

[Serializable]
public sealed class InventoryItemState
{
    public string stackId = string.Empty;
    public string itemId = string.Empty;
    public int quantity = 1;
    public int displayOrder;
    public bool isSeen;
    public bool isRead;
}
