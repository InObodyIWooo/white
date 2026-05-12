using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class PickupFeedbackService : MonoBehaviour
{
    public static PickupFeedbackService Instance { get; private set; }

    [Header("References")]
    [SerializeField] private PickupFeedController pickupFeedController;
    [SerializeField] private PickupAbsorbEffectController pickupAbsorbEffectController;

    [Header("Behavior")]
    [SerializeField] private bool showFeedForWorldPickups = true;
    [SerializeField] private bool playAbsorbEffectForWorldPickups = true;
    [SerializeField] private bool autoTrackCurrentPlayer = true;
    [SerializeField] private Vector3 fallbackTargetOffset = new(0f, 0.9f, 0f);

    private PlayerController _currentPlayer;
    private PickupFeedbackTarget _currentTarget;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        ResolveCurrentPlayer();
    }

    private void OnEnable()
    {
        PlayerController.Spawned += OnPlayerSpawned;
        PlayerController.Despawned += OnPlayerDespawned;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        PlayerController.Spawned -= OnPlayerSpawned;
        PlayerController.Despawned -= OnPlayerDespawned;
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    public bool ShowWorldPickup(ItemDefinitionSO item, int quantity, Vector3 worldPosition, Transform targetOverride = null)
    {
        bool shown = false;

        if (showFeedForWorldPickups && pickupFeedController != null)
        {
            TryResolveQuality(item, out ItemQualityDefinition quality);
            shown |= pickupFeedController.Show(new PickupFeedEntryRequest(
                item != null ? item.icon : null,
                Mathf.Max(1, quantity),
                item != null ? item.GetDisplayName() : string.Empty,
                item != null ? InventoryService.NormalizeId(item.itemId) : string.Empty,
                quality != null,
                quality != null ? quality.displayNameColor : Color.white));
        }

        if (playAbsorbEffectForWorldPickups && pickupAbsorbEffectController != null)
        {
            Transform target = ResolveFeedbackTarget(targetOverride);
            shown |= pickupAbsorbEffectController.Play(item, quantity, worldPosition, target);
        }

        return shown;
    }

    public bool ShowFeedOnly(ItemDefinitionSO item, int quantity)
    {
        if (pickupFeedController == null)
            return false;

        TryResolveQuality(item, out ItemQualityDefinition quality);
        return pickupFeedController.Show(new PickupFeedEntryRequest(
            item != null ? item.icon : null,
            Mathf.Max(1, quantity),
            item != null ? item.GetDisplayName() : string.Empty,
            item != null ? InventoryService.NormalizeId(item.itemId) : string.Empty,
            quality != null,
            quality != null ? quality.displayNameColor : Color.white));
    }

    public static bool TryShowWorldPickup(ItemDefinitionSO item, int quantity, Vector3 worldPosition, Transform targetOverride = null)
    {
        PickupFeedbackService service = ResolveInstance();
        return service != null && service.ShowWorldPickup(item, quantity, worldPosition, targetOverride);
    }

    public static bool TryShowFeedOnly(ItemDefinitionSO item, int quantity)
    {
        PickupFeedbackService service = ResolveInstance();
        return service != null && service.ShowFeedOnly(item, quantity);
    }

    private void OnPlayerSpawned(PlayerController player)
    {
        _currentPlayer = player;
        _currentTarget = player != null ? player.GetComponentInChildren<PickupFeedbackTarget>(true) : null;
    }

    private void OnPlayerDespawned(PlayerController player)
    {
        if (_currentPlayer != player)
            return;

        _currentPlayer = null;
        _currentTarget = null;
    }

    private void OnSceneLoaded(Scene _, LoadSceneMode __)
    {
        if (autoTrackCurrentPlayer)
            ResolveCurrentPlayer();
    }

    private void ResolveCurrentPlayer()
    {
        if (!autoTrackCurrentPlayer)
            return;

        _currentPlayer = FindObjectOfType<PlayerController>(true);
        _currentTarget = _currentPlayer != null ? _currentPlayer.GetComponentInChildren<PickupFeedbackTarget>(true) : null;
    }

    private Transform ResolveFeedbackTarget(Transform explicitTarget)
    {
        if (explicitTarget != null)
        {
            PickupFeedbackTarget explicitMarker = explicitTarget.GetComponentInChildren<PickupFeedbackTarget>(true);
            if (explicitMarker != null)
                return explicitMarker.transform;

            return explicitTarget;
        }

        if (_currentTarget != null)
            return _currentTarget.transform;

        if (_currentPlayer != null)
            return _currentPlayer.transform;

        ResolveCurrentPlayer();
        if (_currentTarget != null)
            return _currentTarget.transform;
        if (_currentPlayer != null)
            return _currentPlayer.transform;

        return null;
    }

    private static PickupFeedbackService ResolveInstance()
    {
        if (Instance != null)
            return Instance;

        return FindObjectOfType<PickupFeedbackService>(true);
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
