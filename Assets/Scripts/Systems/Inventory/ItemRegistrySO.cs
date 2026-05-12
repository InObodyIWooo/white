using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Game/Items/Item Registry")]
public sealed class ItemRegistrySO : ScriptableObject
{
    [SerializeField] private List<ItemQualityDefinition> qualities = new();
    [SerializeField] private List<ItemDefinitionSO> items = new();

    public IReadOnlyList<ItemQualityDefinition> Qualities => qualities;
    public IReadOnlyList<ItemDefinitionSO> Items => items;

    public bool TryGetQuality(int qualityId, out ItemQualityDefinition quality)
    {
        for (int i = 0; i < qualities.Count; i++)
        {
            ItemQualityDefinition candidate = qualities[i];
            if (candidate == null || candidate.qualityId != qualityId)
                continue;

            quality = candidate;
            return true;
        }

        quality = null;
        return false;
    }
}
