using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider2D))]
public sealed class WorldAbilityAffixPickup : MonoBehaviour, IInteractable
{
    [SerializeField] private CombatEntrySO affixEntry;
    [SerializeField] private AbilityCardAffixPoolManager affixPoolManager;
    [SerializeField] private AbilityCardRunAffixPickupFlowController flowController;
    [SerializeField] private bool useAffixPoolWhenAffixEntryMissing = true;
    [SerializeField] private bool autoResolveAffixPoolManager = true;
    [SerializeField] private bool autoResolveFlowController = true;
    [SerializeField] private Collider2D interactionCollider;
    [SerializeField] private GameObject consumeVisualRoot;
    [SerializeField] private bool destroyOnConsume = true;

    [Header("Debug")]
    [SerializeField] private bool repeatableTestMode = false;

    private bool _consumed;
    private CombatEntrySO _resolvedAffixEntry;
    private bool _hasResolvedAffix;

    public Transform InteractionTransform => transform;
    public CombatEntrySO AffixEntry => affixEntry != null ? affixEntry : _resolvedAffixEntry;

    private void Awake()
    {
        if (interactionCollider == null)
            interactionCollider = GetComponent<Collider2D>();

        ResolveAffixPoolManager();
        ResolveFlowController();
    }

    public bool CanInteract(PlayerInteractor interactor)
    {
        if (_consumed || ResolveFlowController() == null)
            return false;

        if (affixEntry != null || _resolvedAffixEntry != null)
            return true;

        return useAffixPoolWhenAffixEntryMissing &&
               ResolveAffixPoolManager() != null &&
               affixPoolManager.HasAvailableAffixes;
    }

    public bool Interact(PlayerInteractor interactor)
    {
        if (!CanInteract(interactor))
            return false;

        if (!TryResolveAffixEntry())
            return false;

        return flowController != null && flowController.TryBeginPickup(this, interactor);
    }

    public void Consume()
    {
        if (_consumed)
            return;

        if (repeatableTestMode)
        {
            ResetRepeatableStateAfterConsume();
            return;
        }

        _consumed = true;
        if (interactionCollider != null)
            interactionCollider.enabled = false;

        if (consumeVisualRoot != null)
            consumeVisualRoot.SetActive(false);

        if (destroyOnConsume)
            Destroy(gameObject);
    }

    private void ResetRepeatableStateAfterConsume()
    {
        if (affixEntry != null)
            return;

        _resolvedAffixEntry = null;
        _hasResolvedAffix = false;
    }

    private bool TryResolveAffixEntry()
    {
        if (affixEntry != null)
            return true;
        if (_hasResolvedAffix)
            return _resolvedAffixEntry != null;
        if (!useAffixPoolWhenAffixEntryMissing)
            return false;

        AbilityCardAffixPoolManager poolManager = ResolveAffixPoolManager();
        _hasResolvedAffix = true;
        if (poolManager == null || !poolManager.TryRollAffix(out _resolvedAffixEntry))
        {
            _resolvedAffixEntry = null;
            return false;
        }

        return _resolvedAffixEntry != null;
    }

    private AbilityCardAffixPoolManager ResolveAffixPoolManager()
    {
        if (affixPoolManager != null || !autoResolveAffixPoolManager)
            return affixPoolManager;

        affixPoolManager = FindObjectOfType<AbilityCardAffixPoolManager>(true);
        return affixPoolManager;
    }

    private AbilityCardRunAffixPickupFlowController ResolveFlowController()
    {
        if (flowController != null || !autoResolveFlowController)
            return flowController;

        flowController = FindObjectOfType<AbilityCardRunAffixPickupFlowController>(true);
        return flowController;
    }
}
