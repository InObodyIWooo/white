using System;
using UnityEngine;

[Serializable]
public sealed class PickupFeedEntryRequest
{
    public Sprite icon;
    public int quantity = 1;
    public string label = string.Empty;
    public string key = string.Empty;
    public bool useLabelColor;
    public Color labelColor = Color.white;

    public PickupFeedEntryRequest()
    {
    }

    public PickupFeedEntryRequest(Sprite icon, int quantity, string label = "", string key = "", bool useLabelColor = false, Color? labelColor = null)
    {
        this.icon = icon;
        this.quantity = Mathf.Max(1, quantity);
        this.label = label ?? string.Empty;
        this.key = key ?? string.Empty;
        this.useLabelColor = useLabelColor;
        this.labelColor = labelColor ?? Color.white;
    }

    public bool IsValid()
    {
        return icon != null || quantity > 0 || !string.IsNullOrWhiteSpace(label);
    }
}
