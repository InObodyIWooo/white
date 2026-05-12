using System;
using System.Collections.Generic;

[Serializable]
public sealed class AbilityCardAffixDiscoveryStateData
{
    public string cardId = string.Empty;
    public List<string> discoveredAffixIds = new();
}
