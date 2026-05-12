using System.Collections;
using System.Collections.Generic;
using Cainos.PixelArtPlatformer_Dungeon;
using UnityEngine;
using UnityEngine.Serialization;

[DisallowMultipleComponent]
public sealed class LootChestInteractable : MonoBehaviour, IInteractable
{
    [Header("Content")]
    [SerializeField] private List<ChestDropEntry> fixedDrops = new();

    [Header("References")]
    [SerializeField] private Chest chest;
    [SerializeField] private Transform spawnPoint;
    [FormerlySerializedAs("pickupPrefab")]
    [SerializeField] private GameObject pickupPrefabObject;

    [Header("Timing")]
    [SerializeField, Min(0f)] private float spawnDelayAfterOpen = 0.2f;
    [SerializeField, Min(0f)] private float spawnInterval = 0.08f;

    [Header("Behavior")]
    [SerializeField] private bool allowRepeatedToggle;
    [SerializeField] private bool spawnDropsEveryOpen;

    [Header("Launch")]
    [SerializeField] private LayerMask landingMask = ~0;
    [SerializeField, Min(0f)] private float launchSpeedMin = 4.25f;
    [SerializeField, Min(0f)] private float launchSpeedMax = 5.75f;
    [SerializeField, Range(0f, 180f)] private float launchAngleMin = 72f;
    [SerializeField, Range(0f, 180f)] private float launchAngleMax = 108f;
    [SerializeField] private float horizontalVelocityBiasPerIndex = 0.45f;
    [SerializeField] private float angularVelocityMin = -270f;
    [SerializeField] private float angularVelocityMax = 270f;

    private readonly List<ChestDropEntry> _resolvedDrops = new();
    private bool _hasOpenedOnce;
    private bool _hasSpawnedDrops;
    private Coroutine _spawnRoutine;

    public Transform InteractionTransform => spawnPoint != null ? spawnPoint : transform;
    public IReadOnlyList<ChestDropEntry> FixedDrops => fixedDrops;

    private void Awake()
    {
        if (chest == null)
            chest = GetComponent<Chest>();
        if (spawnPoint == null)
            spawnPoint = transform;
    }

    public bool CanInteract(PlayerInteractor interactor)
    {
        return chest != null && (allowRepeatedToggle || !_hasOpenedOnce);
    }

    public bool Interact(PlayerInteractor interactor)
    {
        if (!CanInteract(interactor))
            return false;

        if (allowRepeatedToggle && chest.IsOpened)
        {
            CloseChest();
            return true;
        }

        OpenChest(interactor);
        return true;
    }

    private void OpenChest(PlayerInteractor interactor)
    {
        _hasOpenedOnce = true;
        interactor?.TriggerChestOpenAnimation(transform.position);
        chest.Open();

        bool shouldSpawnDrops = !_hasSpawnedDrops || spawnDropsEveryOpen;
        if (!shouldSpawnDrops)
            return;

        if (_spawnRoutine != null)
            StopCoroutine(_spawnRoutine);

        PlayerEquipmentController equipmentController = ResolveEquipmentController(interactor);
        _spawnRoutine = StartCoroutine(SpawnDropsRoutine(equipmentController));
    }

    private void CloseChest()
    {
        if (_spawnRoutine != null)
        {
            StopCoroutine(_spawnRoutine);
            _spawnRoutine = null;
        }

        chest.Close();
    }

    private IEnumerator SpawnDropsRoutine(PlayerEquipmentController equipmentController)
    {
        if (spawnDelayAfterOpen > 0f)
            yield return new WaitForSeconds(spawnDelayAfterOpen);

        if (allowRepeatedToggle && !chest.IsOpened)
        {
            _spawnRoutine = null;
            yield break;
        }

        ResolveDrops(_resolvedDrops, equipmentController);
        _hasSpawnedDrops = true;

        if (_resolvedDrops.Count == 0)
        {
            _spawnRoutine = null;
            yield break;
        }

        Vector3 origin = spawnPoint != null ? spawnPoint.position : transform.position;
        for (int i = 0; i < _resolvedDrops.Count; i++)
        {
            if (allowRepeatedToggle && !chest.IsOpened)
                break;

            ChestDropEntry entry = _resolvedDrops[i];
            WorldItemPickup pickup = SpawnPickup(entry, origin);
            if (pickup != null)
            {
                pickup.SetLandingMask(landingMask);
                pickup.LaunchWithVelocity(origin, GetLaunchVelocity(i, _resolvedDrops.Count), GetLaunchAngularVelocity());
            }

            if (spawnInterval > 0f && i < _resolvedDrops.Count - 1)
                yield return new WaitForSeconds(spawnInterval);
        }

        _spawnRoutine = null;
    }

    private void ResolveDrops(List<ChestDropEntry> result, PlayerEquipmentController equipmentController)
    {
        result.Clear();

        if (fixedDrops == null)
            return;

        for (int i = 0; i < fixedDrops.Count; i++)
        {
            ChestDropEntry entry = fixedDrops[i];
            if (!ShouldSpawn(entry, equipmentController))
                continue;

            result.Add(entry);
        }
    }

    private bool ShouldSpawn(ChestDropEntry entry, PlayerEquipmentController equipmentController)
    {
        if (entry == null || !entry.IsValid())
            return false;

        if (!entry.skipIfAlreadyOwned)
            return true;

        return !InventoryService.Instance.ContainsOwnedItem(entry.item.itemId, equipmentController);
    }

    private static PlayerEquipmentController ResolveEquipmentController(PlayerInteractor interactor)
    {
        if (interactor == null)
            return null;

        PlayerController player = interactor.GetComponentInParent<PlayerController>();
        return player != null ? player.EquipmentController : null;
    }

    private WorldItemPickup SpawnPickup(ChestDropEntry entry, Vector3 origin)
    {
        if (entry == null || entry.item == null)
            return null;

        WorldItemPickup pickup = pickupPrefabObject != null
            ? InstantiatePickupFromPrefab(origin)
            : CreateRuntimePickup(entry, origin);

        if (pickup == null)
            return null;

        pickup.Initialize(entry.item, entry.quantity);
        return pickup;
    }

    private WorldItemPickup CreateRuntimePickup(ChestDropEntry entry, Vector3 origin)
    {
        string itemName = entry != null && entry.item != null
            ? entry.item.GetDisplayName()
            : Application.isPlaying
                ? GameLocalizationService.Instance.Get("loot.pickup", "Pickup")
                : "Pickup";
        GameObject pickupObject = new($"{name}_{itemName}_Pickup");
        pickupObject.transform.position = origin;

        SpriteRenderer renderer = pickupObject.AddComponent<SpriteRenderer>();
        renderer.sortingLayerID = ResolveSortingLayerId();
        renderer.sortingOrder = ResolveSortingOrder() + 1;

        Rigidbody2D body = pickupObject.AddComponent<Rigidbody2D>();
        body.gravityScale = 0f;
        body.simulated = false;

        CircleCollider2D collider2D = pickupObject.AddComponent<CircleCollider2D>();
        collider2D.isTrigger = true;
        collider2D.radius = 0.4f;

        return pickupObject.AddComponent<WorldItemPickup>();
    }

    private WorldItemPickup InstantiatePickupFromPrefab(Vector3 origin)
    {
        GameObject pickupObject = Instantiate(pickupPrefabObject, origin, Quaternion.identity);
        if (pickupObject == null)
            return null;

        WorldItemPickup pickup = pickupObject.GetComponent<WorldItemPickup>();
        if (pickup == null)
            pickup = pickupObject.GetComponentInChildren<WorldItemPickup>(true);

        if (pickup != null)
            return pickup;

        Debug.LogWarning($"[LootChestInteractable] Prefab '{pickupPrefabObject.name}' is missing a WorldItemPickup component.", this);
        Destroy(pickupObject);
        return null;
    }

    private Vector2 GetLaunchVelocity(int index, int totalCount)
    {
        float center = (totalCount - 1) * 0.5f;
        float speed = RandomManager.RangeFloat(launchSpeedMin, launchSpeedMax, RandomStream.Loot);
        float angle = RandomManager.RangeFloat(Mathf.Min(launchAngleMin, launchAngleMax), Mathf.Max(launchAngleMin, launchAngleMax), RandomStream.Loot);
        float radians = angle * Mathf.Deg2Rad;

        Vector2 velocity = new(Mathf.Cos(radians), Mathf.Sin(radians));
        velocity *= speed;
        velocity.x += (index - center) * horizontalVelocityBiasPerIndex;
        return velocity;
    }

    private float GetLaunchAngularVelocity()
    {
        float min = Mathf.Min(angularVelocityMin, angularVelocityMax);
        float max = Mathf.Max(angularVelocityMin, angularVelocityMax);
        return RandomManager.RangeFloat(min, max, RandomStream.Loot);
    }

    private int ResolveSortingLayerId()
    {
        SpriteRenderer chestRenderer = chest != null ? chest.GetComponent<SpriteRenderer>() : null;
        return chestRenderer != null ? chestRenderer.sortingLayerID : 0;
    }

    private int ResolveSortingOrder()
    {
        SpriteRenderer chestRenderer = chest != null ? chest.GetComponent<SpriteRenderer>() : null;
        return chestRenderer != null ? chestRenderer.sortingOrder : 0;
    }
}
