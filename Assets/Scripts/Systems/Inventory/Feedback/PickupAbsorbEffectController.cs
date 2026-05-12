using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PickupAbsorbEffectController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private GameObject orbPrefabObject;
    [SerializeField] private Transform orbSpawnParent;
    [SerializeField] private Sprite defaultOrbSprite;

    [Header("Visuals")]
    [SerializeField] private string fallbackSortingLayerName = "Default";
    [SerializeField] private int fallbackSortingOrder = 200;

    [Header("Motion")]
    [SerializeField, Min(0f)] private float launchSpeed = 3.4f;
    [SerializeField] private float launchAngle = 90f;
    [SerializeField, Min(0f)] private float initialVelocityHoldDuration = 0.08f;
    [SerializeField, Min(0f)] private float maxTurnDegreesPerSecond = 420f;
    [SerializeField, Min(0f)] private float pathOffsetAmount = 0.16f;
    [SerializeField, Min(0.01f)] private float convergeDistance = 1.2f;
    [SerializeField, Min(0f)] private float minSpeedNearTarget = 1.1f;
    [SerializeField, Min(0f)] private float nearTangentialDamping = 10f;
    [SerializeField, Min(0.01f)] private float shrinkStartDistance = 0.5f;
    [SerializeField, Range(0f, 1f)] private float motionRandomness = 0.15f;

    private readonly Stack<PickupAbsorbOrb> _pooledOrbs = new();

    public bool Play(ItemDefinitionSO item, int quantity, Vector3 worldPosition, Transform targetTransform)
    {
        if (targetTransform == null)
            return false;

        Sprite sprite = defaultOrbSprite != null ? defaultOrbSprite : item != null ? item.icon : null;
        if (sprite == null && orbPrefabObject == null)
            return false;

        PickupAbsorbOrb orb = GetOrCreateOrb();
        if (orb == null)
            return false;

        float randomFactor = Mathf.Clamp01(motionRandomness);
        float randomizedAngle = launchAngle + RandomManager.RangeFloat(-24f * randomFactor, 24f * randomFactor, RandomStream.Fx);
        float randomizedSpeed = ApplyRandomPercent(launchSpeed, randomFactor);
        float randomizedHoldDuration = ApplyRandomPercent(initialVelocityHoldDuration, randomFactor);
        float randomizedConvergeDistance = Mathf.Max(0.01f, ApplyRandomPercent(convergeDistance, randomFactor));
        float randomizedPathOffsetAmount = Mathf.Max(0f, ApplyRandomPercent(pathOffsetAmount, randomFactor));
        bool useSpriteColorOverride = TryResolveQuality(item, out ItemQualityDefinition quality) && quality != null;
        bool useTrailColorOverride = useSpriteColorOverride;

        orb.Initialize(
            sprite,
            useSpriteColorOverride,
            useSpriteColorOverride ? quality.pickupEffectColor : Color.white,
            useTrailColorOverride,
            useTrailColorOverride ? quality.pickupEffectColor : Color.white,
            worldPosition,
            targetTransform,
            targetTransform.position,
            GetLaunchDirection(randomizedAngle),
            Mathf.Max(0f, randomizedSpeed),
            Mathf.Max(0f, randomizedHoldDuration),
            Mathf.Max(0f, maxTurnDegreesPerSecond),
            Mathf.Max(0f, randomizedPathOffsetAmount),
            randomizedConvergeDistance,
            Mathf.Max(0f, minSpeedNearTarget),
            Mathf.Max(0f, nearTangentialDamping),
            Mathf.Max(0.01f, shrinkStartDistance),
            ReleaseOrb);
        orb.transform.SetParent(orbSpawnParent, true);
        return true;
    }

    public void ClearAllImmediate()
    {
        while (_pooledOrbs.Count > 0)
        {
            PickupAbsorbOrb orb = _pooledOrbs.Pop();
            if (orb != null)
                Destroy(orb.gameObject);
        }
    }

    private PickupAbsorbOrb GetOrCreateOrb()
    {
        while (_pooledOrbs.Count > 0)
        {
            PickupAbsorbOrb pooled = _pooledOrbs.Pop();
            if (pooled != null)
                return pooled;
        }

        if (orbPrefabObject != null)
        {
            GameObject orbObject = Instantiate(orbPrefabObject, orbSpawnParent);
            PickupAbsorbOrb prefabOrb = orbObject.GetComponent<PickupAbsorbOrb>();
            if (prefabOrb == null)
                prefabOrb = orbObject.GetComponentInChildren<PickupAbsorbOrb>(true);

            if (prefabOrb != null)
            {
                prefabOrb.HideImmediate();
                return prefabOrb;
            }

            Debug.LogWarning($"[PickupAbsorbEffectController] Prefab '{orbPrefabObject.name}' is missing PickupAbsorbOrb.", this);
            Destroy(orbObject);
            return null;
        }

        GameObject runtimeOrb = new("PickupAbsorbOrb");
        if (orbSpawnParent != null)
            runtimeOrb.transform.SetParent(orbSpawnParent, false);

        SpriteRenderer renderer = runtimeOrb.AddComponent<SpriteRenderer>();
        if (!string.IsNullOrWhiteSpace(fallbackSortingLayerName))
            renderer.sortingLayerName = fallbackSortingLayerName.Trim();
        renderer.sortingOrder = fallbackSortingOrder;
        PickupAbsorbOrb runtimeOrbComponent = runtimeOrb.AddComponent<PickupAbsorbOrb>();
        runtimeOrbComponent.HideImmediate();
        return runtimeOrbComponent;
    }

    private void ReleaseOrb(PickupAbsorbOrb orb)
    {
        if (orb == null)
            return;

        orb.HideImmediate();
        _pooledOrbs.Push(orb);
    }

    private static float ApplyRandomPercent(float baseValue, float randomFactor)
    {
        if (baseValue <= 0f || randomFactor <= 0f)
            return Mathf.Max(0f, baseValue);

        float multiplier = RandomManager.RangeFloat(1f - randomFactor, 1f + randomFactor, RandomStream.Fx);
        return Mathf.Max(0f, baseValue * multiplier);
    }

    private static Vector2 GetLaunchDirection(float angleDegrees)
    {
        float angle = angleDegrees * Mathf.Deg2Rad;
        return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
    }

    private static bool TryResolveQuality(ItemDefinitionSO item, out ItemQualityDefinition quality)
    {
        quality = null;
        if (item == null || !InventoryService.HasInstance)
            return false;

        InventoryService inventory = InventoryService.Instance;
        return inventory != null && inventory.TryGetItemQuality(item, out quality) && quality != null;
    }
}
