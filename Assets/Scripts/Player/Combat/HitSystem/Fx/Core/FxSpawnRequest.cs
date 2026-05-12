using UnityEngine;

public readonly struct FxSpawnRequest
{
    public readonly GameObject Prefab;
    public readonly Vector3 Position;
    public readonly Quaternion Rotation;
    public readonly Transform Parent;
    public readonly Transform FollowTarget;
    public readonly Vector3 FollowOffset;
    public readonly Vector3 Scale;
    public readonly bool UseScale;
    public readonly float LifetimeOverride;
    public readonly bool UseUnscaledTime;
    public readonly bool HasUseUnscaledTimeOverride;

    public FxSpawnRequest(
        GameObject prefab,
        Vector3 position,
        Quaternion rotation,
        Transform parent = null,
        Transform followTarget = null,
        Vector3 followOffset = default,
        Vector3 scale = default,
        bool useScale = false,
        float lifetimeOverride = -1f,
        bool useUnscaledTime = false,
        bool hasUseUnscaledTimeOverride = false)
    {
        Prefab = prefab;
        Position = position;
        Rotation = rotation;
        Parent = parent;
        FollowTarget = followTarget;
        FollowOffset = followOffset;
        Scale = scale;
        UseScale = useScale;
        LifetimeOverride = lifetimeOverride;
        UseUnscaledTime = useUnscaledTime;
        HasUseUnscaledTimeOverride = hasUseUnscaledTimeOverride;
    }

    public static FxSpawnRequest At(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent = null)
    {
        return new FxSpawnRequest(prefab, position, rotation, parent);
    }

    public static FxSpawnRequest Follow(GameObject prefab, Transform followTarget, Vector3 localOffset, Quaternion localRotation, Transform parent = null)
    {
        return new FxSpawnRequest(
            prefab: prefab,
            position: followTarget != null ? followTarget.position : Vector3.zero,
            rotation: localRotation,
            parent: parent,
            followTarget: followTarget,
            followOffset: localOffset);
    }

    public FxSpawnRequest WithScale(Vector3 scale)
    {
        return new FxSpawnRequest(
            Prefab,
            Position,
            Rotation,
            Parent,
            FollowTarget,
            FollowOffset,
            scale,
            useScale: true,
            LifetimeOverride,
            UseUnscaledTime,
            HasUseUnscaledTimeOverride);
    }

    public FxSpawnRequest WithLifetime(float lifetime)
    {
        return new FxSpawnRequest(
            Prefab,
            Position,
            Rotation,
            Parent,
            FollowTarget,
            FollowOffset,
            Scale,
            UseScale,
            lifetime,
            UseUnscaledTime,
            HasUseUnscaledTimeOverride);
    }

    public FxSpawnRequest WithUnscaledTime(bool useUnscaledTime)
    {
        return new FxSpawnRequest(
            Prefab,
            Position,
            Rotation,
            Parent,
            FollowTarget,
            FollowOffset,
            Scale,
            UseScale,
            LifetimeOverride,
            useUnscaledTime,
            hasUseUnscaledTimeOverride: true);
    }
}
