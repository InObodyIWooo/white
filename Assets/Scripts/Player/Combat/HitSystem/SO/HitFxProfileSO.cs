using UnityEngine;

[CreateAssetMenu(menuName = "Game/Combat/Hit FX Profile")]
public sealed class HitFxProfileSO : ScriptableObject
{
    [Header("Hit FX")]
    public HitFxEntry hitFx;

    [Header("Block FX")]
    public HitFxEntry blockFx;

    [Header("Parry FX")]
    public HitFxEntry parryFx;

    public HitFxEntry GetEntry(GuardResolveType guardType)
    {
        return guardType switch
        {
            GuardResolveType.Parry => parryFx,
            GuardResolveType.Block => blockFx,
            _ => hitFx
        };
    }
}

[System.Serializable]
public struct HitFxEntry
{
    public GameObject prefab;
    public HitFxSpawnMode spawnMode;
    public HitFxAttachMode attachMode;
    public HitFxAnchor anchor;
    public Vector3 localOffset;
    [Min(0f)] public float lifetimeOverride;
}

public enum HitFxSpawnMode
{
    HitPoint,
    TargetCenter,
    Anchor
}

public enum HitFxAnchor
{
    Hit,
    Block,
    Parry,
    Custom1,
    Custom2
}

public enum HitFxAttachMode
{
    World,
    FollowTarget,
    FollowAnchor
}
