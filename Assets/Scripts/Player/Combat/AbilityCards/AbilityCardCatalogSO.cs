using UnityEngine;

[CreateAssetMenu(menuName = "Game/Combat/Ability Cards/Catalog")]
public sealed class AbilityCardCatalogSO : ScriptableObject
{
    public AbilityCardDefinitionSO[] cards;
}
