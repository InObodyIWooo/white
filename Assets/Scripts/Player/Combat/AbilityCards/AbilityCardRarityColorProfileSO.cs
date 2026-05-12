using System;
using UnityEngine;

[Serializable]
public struct AbilityCardRarityColorEntry
{
    public AbilityCardRarity rarity;
    public Color color;
}

[CreateAssetMenu(menuName = "Game/Combat/Ability Cards/Rarity Color Profile")]
public sealed class AbilityCardRarityColorProfileSO : ScriptableObject
{
    public Color defaultColor = Color.white;
    public AbilityCardRarityColorEntry[] entries;

    public Color ResolveColor(AbilityCardRarity rarity)
    {
        if (entries != null)
        {
            for (int i = 0; i < entries.Length; i++)
            {
                if (entries[i].rarity == rarity)
                    return entries[i].color;
            }
        }

        return defaultColor;
    }
}
