using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public sealed class InGameInventoryPageController : MonoBehaviour
{
    private sealed class PointerHoverRelay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public event Action PointerEntered;
        public event Action PointerExited;

        public void OnPointerEnter(PointerEventData eventData)
        {
            PointerEntered?.Invoke();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            PointerExited?.Invoke();
        }
    }

    private sealed class InventoryViewEntry
    {
        public string stackId;
        public string itemId;
        public InventoryItemState state;
        public ItemDefinitionSO definition;
    }

    private enum ActionContextKind
    {
        None = 0,
        InventoryStack = 1,
        EquippedSlot = 2
    }

    [Serializable]
    private sealed class AccessorySlotUiBinding
    {
        public Button button;
        public Image iconImage;
    }

    [Serializable]
    private sealed class StatRowDefinition
    {
        public PlayerStatDisplayId statId = PlayerStatDisplayId.MaxHealth;
        public string label = "Stat";
        public string format = "{0:0.##}";
    }

    [Header("Slots")]
    [SerializeField] private RectTransform slotsRoot;
    [SerializeField] private GameObject slotPrefabObject;
    [SerializeField, Min(1)] private int slotCount = 24;

    [Header("Detail Panel")]
    [SerializeField] private GameObject detailPanelRoot;
    [SerializeField] private RectTransform detailPanelRect;
    [SerializeField] private TMP_Text detailNameText;
    [SerializeField] private TMP_Text detailDescriptionText;
    [SerializeField] private Vector2 detailPanelOffset;
    [SerializeField] private bool ignoreDetailPanelRaycasts = true;

    [Header("Use Action")]
    [SerializeField] private GameObject useActionRoot;
    [SerializeField] private RectTransform useActionRect;
    [SerializeField] private Button useButton;
    [SerializeField] private Button discardButton;
    [SerializeField] private TMP_Text useButtonLabel;
    [SerializeField] private TMP_Text discardButtonLabel;
    [SerializeField] private string defaultUseButtonLabel = "Use";
    [SerializeField] private string skillBookUseButtonLabel = "Read";
    [SerializeField] private string defaultEquipButtonLabel = "Equip";
    [SerializeField] private string defaultDiscardButtonLabel = "Discard";
    [SerializeField] private string defaultUnequipButtonLabel = "Unequip";
    [SerializeField] private Vector2 useActionOffset;
    [SerializeField, Min(0f)] private float useActionHoverExitHideDelay = 0.08f;

    [Header("Accessory Equipment")]
    [SerializeField] private Image equipSelectionOverlay;
    [SerializeField, Range(0f, 1f)] private float equipSelectionOverlayAlpha = 0.6f;
    [SerializeField] private RectTransform accessorySlotsRoot;
    [SerializeField] private RectTransform accessorySlotsNormalParent;
    [SerializeField] private RectTransform accessorySlotsFocusParent;
    [SerializeField] private AccessorySlotUiBinding[] accessorySlotBindings;
    [SerializeField] private string equippedStatusFormat = "Equipped: {0}";
    [SerializeField] private string equipCancelledStatus = "Equip cancelled.";

    [Header("Stats")]
    [SerializeField] private RectTransform statsRoot;
    [SerializeField] private GameObject statRowPrefabObject;
    [SerializeField] private StatRowDefinition[] statRowDefinitions;

    [Header("Pagination")]
    [SerializeField] private Button previousPageButton;
    [SerializeField] private Button nextPageButton;
    [SerializeField] private TMP_Text pageLabelText;
    [SerializeField] private string pageLabelFormat = "Page {0}/{1}";
    [SerializeField, Min(1)] private int basePageCount = 1;

    [Header("Sorting")]
    [SerializeField] private Button sortByItemIdButton;
    [SerializeField] private TMP_Text sortModeLabelText;
    [SerializeField] private string itemIdSortLabel = "Sort: ItemId";

    [Header("Debug")]
    [SerializeField] private Button clearInventoryButton;
    [SerializeField] private string clearedInventoryStatus = "Inventory cleared.";

    [Header("Status")]
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private string usedStatusFormat = "Used: {0}";
    [SerializeField] private string discardedStatusFormat = "Discarded: {0}";

    private readonly List<InventoryViewEntry> _entries = new();
    private readonly List<InGameInventorySlotView> _slotViews = new();
    private readonly List<InGameInventoryStatRowView> _statRowViews = new();

    private InventoryService _inventory;
    private PlayerEquipmentController _equipment;
    private bool _initialized;
    private bool _uiWired;
    private int _currentPageIndex;
    private string _hoveredStackId = string.Empty;
    private string _hoveredAccessorySlotId = string.Empty;
    private string _pendingEquipStackId = string.Empty;
    private bool _detailPanelBaseCaptured;
    private Vector2 _detailPanelBaseAnchoredPosition;
    private bool _useActionBaseCaptured;
    private Vector2 _useActionBaseAnchoredPosition;
    private bool _pointerInsideUseAction;
    private float _useActionHideBlockedUntil;
    private Color _defaultDetailNameColor = Color.white;
    private bool _equipSelectionMode;
    private PlayerController playerController;
    private PlayerController _boundPlayer;
    private PlayerStatController _boundStatController;
    private HitEffectController _boundHealthSource;
    private ActionContextKind _actionContextKind;
    private string _actionContextId = string.Empty;
    private Action _primaryAction;
    private string _primaryActionLabel = string.Empty;
    private Action _secondaryAction;
    private string _secondaryActionLabel = string.Empty;

    private void Awake()
    {
        if (detailNameText != null)
            _defaultDetailNameColor = detailNameText.color;
        EnsureInitialized();
    }

    private void OnEnable()
    {
        PlayerController.Spawned += OnPlayerSpawned;
        PlayerController.Despawned += OnPlayerDespawned;
        GameLocalizationService.Instance.LanguageChanged += OnLanguageChanged;
        SetPlayerController(playerController);
    }

    private void Update()
    {
        UpdateUseActionHoverVisibility();
    }

    private void OnDisable()
    {
        _hoveredStackId = string.Empty;
        _hoveredAccessorySlotId = string.Empty;
        _pointerInsideUseAction = false;
        _useActionHideBlockedUntil = 0f;
        ClearActionPanelContext();
        SetUseActionVisible(false);

        PlayerController.Spawned -= OnPlayerSpawned;
        PlayerController.Despawned -= OnPlayerDespawned;
        if (GameLocalizationService.HasInstance)
            GameLocalizationService.Instance.LanguageChanged -= OnLanguageChanged;
    }

    private void OnDestroy()
    {
        if (_inventory != null)
            _inventory.InventoryChanged -= OnInventoryChanged;
        if (_equipment != null)
            _equipment.EquipmentChanged -= OnEquipmentChanged;
        if (_boundStatController != null)
            _boundStatController.StatsChanged -= OnBoundStatsChanged;
        if (_boundHealthSource != null)
            _boundHealthSource.HealthChanged -= OnBoundHealthChanged;

        _inventory = null;
        _equipment = null;
        _boundPlayer = null;
        _boundHealthSource = null;
    }

    private void EnsureInitialized()
    {
        if (_initialized)
            return;

        EnsureSlotViews();
        WireUiIfNeeded();
        EnsureStatRows();
        ConfigureDetailPanelRaycastBehavior();
        CaptureDetailPanelBasePosition();
        CaptureUseActionBasePosition();
        SetDetailPanelVisible(false);
        SetUseActionVisible(false);
        SetEquipSelectionOverlayActive(false);
        ApplyDetailFromEntry(null);
        RefreshSortLabel();
        BindInventory();
        SetPlayerController(playerController);
        RefreshAll();
        _initialized = true;
    }

    public void PreviousPage()
    {
        if (_currentPageIndex <= 0)
            return;

        _currentPageIndex--;
        _hoveredStackId = string.Empty;
        RefreshAll();
    }

    public void NextPage()
    {
        int pageCount = GetPageCount();
        if (_currentPageIndex >= pageCount - 1)
            return;

        _currentPageIndex++;
        _hoveredStackId = string.Empty;
        RefreshAll();
    }

    public void SortByItemId()
    {
        BindInventory();
        if (_inventory == null)
        {
            SetStatus(Localize("inventory.service_unavailable", "Inventory service is unavailable."));
            return;
        }

        _hoveredStackId = string.Empty;
        _hoveredAccessorySlotId = string.Empty;
        ClearActionPanelContext();
        _pointerInsideUseAction = false;
        _useActionHideBlockedUntil = 0f;
        _currentPageIndex = 0;

        if (!_inventory.SortStacksByItemId(compactStacks: true))
            RefreshAll();
    }

    public void InvokePrimaryAction()
    {
        Action action = _primaryAction;
        if (action == null)
            return;

        action.Invoke();
    }

    public void InvokeSecondaryAction()
    {
        Action action = _secondaryAction;
        if (action == null)
            return;

        action.Invoke();
    }

    public void ClearInventoryForTesting()
    {
        BindInventory();
        if (_inventory == null)
        {
            SetStatus(Localize("inventory.service_unavailable", "Inventory service is unavailable."));
            return;
        }

        _hoveredStackId = string.Empty;
        _hoveredAccessorySlotId = string.Empty;
        _currentPageIndex = 0;
        ClearActionPanelContext();

        _inventory.ResetToEmptyState(saveAfterReset: true);
        SetStatus(Localize("inventory.cleared", clearedInventoryStatus));
        RefreshAll();
    }

    public void RefreshEquipmentAndStatsPanel()
    {
        RefreshAccessorySlots();
        RefreshStatsPanel();
    }

    public void SetPlayerController(PlayerController player)
    {
        playerController = player;
        BindCurrentPlayer(player);
    }

    public bool TryHandleCancelAction()
    {
        if (!_equipSelectionMode)
            return false;

        ExitEquipSelection(showCancelledStatus: true);
        return true;
    }

    public void HandleMenuClosed()
    {
        ExitEquipSelection(showCancelledStatus: false);
        _hoveredStackId = string.Empty;
        _hoveredAccessorySlotId = string.Empty;
        ClearActionPanelContext();
        RefreshDetailPanel();
    }

    private void BindInventory()
    {
        InventoryService inventory = InventoryService.Instance;
        if (_inventory == inventory)
            return;

        if (_inventory != null)
            _inventory.InventoryChanged -= OnInventoryChanged;

        _inventory = inventory;

        if (_inventory != null)
            _inventory.InventoryChanged += OnInventoryChanged;
    }

    private void BindCurrentPlayer(PlayerController player)
    {
        if (_boundPlayer == player)
            return;

        if (_equipment != null)
            _equipment.EquipmentChanged -= OnEquipmentChanged;
        if (_boundStatController != null)
            _boundStatController.StatsChanged -= OnBoundStatsChanged;
        if (_boundHealthSource != null)
            _boundHealthSource.HealthChanged -= OnBoundHealthChanged;

        _boundPlayer = player;
        _equipment = _boundPlayer != null ? _boundPlayer.EquipmentController : null;
        _boundStatController = _boundPlayer != null ? _boundPlayer.StatController : null;
        _boundHealthSource = _boundPlayer != null ? _boundPlayer.HitEffects : null;

        if (_equipment != null)
            _equipment.EquipmentChanged += OnEquipmentChanged;
        if (_boundStatController != null)
            _boundStatController.StatsChanged += OnBoundStatsChanged;
        if (_boundHealthSource != null)
            _boundHealthSource.HealthChanged += OnBoundHealthChanged;

        RefreshAccessorySlots();
        RefreshStatsPanel();
        RefreshActionPanel();
    }

    private void OnInventoryChanged()
    {
        RefreshAll();
    }

    private void OnEquipmentChanged()
    {
        RefreshAccessorySlots();
        RefreshStatsPanel();
        RefreshActionPanel();
    }

    private void OnBoundStatsChanged()
    {
        RefreshStatsPanel();
    }

    private void OnBoundHealthChanged(float current, float max)
    {
        RefreshStatsPanel();
    }

    private void OnPlayerSpawned(PlayerController player)
    {
        SetPlayerController(player);
    }

    private void OnPlayerDespawned(PlayerController player)
    {
        if (_boundPlayer == player)
            BindCurrentPlayer(null);
    }

    private void EnsureSlotViews()
    {
        if (_slotViews.Count == slotCount && AreSlotViewsValid())
            return;

        ClearSlotViews();

        if (slotsRoot == null || slotPrefabObject == null || slotCount <= 0)
            return;

        for (int i = 0; i < slotCount; i++)
        {
            GameObject slotObject = Instantiate(slotPrefabObject, slotsRoot);
            slotObject.name = $"{slotPrefabObject.name}_{i + 1:00}";

            InGameInventorySlotView slotView = slotObject.GetComponent<InGameInventorySlotView>();
            if (slotView == null)
                slotView = slotObject.GetComponentInChildren<InGameInventorySlotView>(true);

            if (slotView == null)
            {
                Debug.LogWarning($"[InventoryUI] Slot prefab '{slotPrefabObject.name}' is missing InGameInventorySlotView.", this);
                if (Application.isPlaying)
                    Destroy(slotObject);
                else
                    DestroyImmediate(slotObject);
                continue;
            }

            int capturedIndex = i;
            slotView.PointerEntered += () => OnSlotPointerEntered(capturedIndex);
            slotView.PointerExited += () => OnSlotPointerExited(capturedIndex);
            _slotViews.Add(slotView);
        }
    }

    private bool AreSlotViewsValid()
    {
        for (int i = 0; i < _slotViews.Count; i++)
        {
            if (_slotViews[i] == null)
                return false;
        }

        return true;
    }

    private void ClearSlotViews()
    {
        for (int i = 0; i < _slotViews.Count; i++)
        {
            InGameInventorySlotView slotView = _slotViews[i];
            if (slotView == null)
                continue;

            GameObject slotObject = slotView.gameObject;
            if (Application.isPlaying)
                Destroy(slotObject);
            else
                DestroyImmediate(slotObject);
        }

        _slotViews.Clear();
    }

    private void WireUiIfNeeded()
    {
        if (_uiWired)
            return;

        if (previousPageButton != null)
        {
            previousPageButton.onClick.RemoveListener(PreviousPage);
            previousPageButton.onClick.AddListener(PreviousPage);
        }

        if (nextPageButton != null)
        {
            nextPageButton.onClick.RemoveListener(NextPage);
            nextPageButton.onClick.AddListener(NextPage);
        }

        if (sortByItemIdButton != null)
        {
            sortByItemIdButton.onClick.RemoveListener(SortByItemId);
            sortByItemIdButton.onClick.AddListener(SortByItemId);
        }

        if (clearInventoryButton != null)
        {
            clearInventoryButton.onClick.RemoveListener(ClearInventoryForTesting);
            clearInventoryButton.onClick.AddListener(ClearInventoryForTesting);
        }

        if (useButton != null)
        {
            useButton.onClick.RemoveListener(InvokePrimaryAction);
            useButton.onClick.AddListener(InvokePrimaryAction);
        }

        if (discardButton != null)
        {
            discardButton.onClick.RemoveListener(InvokeSecondaryAction);
            discardButton.onClick.AddListener(InvokeSecondaryAction);
        }

        if (accessorySlotBindings != null)
        {
            for (int i = 0; i < accessorySlotBindings.Length; i++)
            {
                AccessorySlotUiBinding binding = accessorySlotBindings[i];
                if (binding == null || binding.button == null)
                    continue;

                int capturedIndex = i;
                binding.button.onClick.AddListener(() => OnAccessorySlotClicked(capturedIndex));
                RegisterHoverCallbacks(binding.button.gameObject,
                    () => OnAccessorySlotPointerEntered(capturedIndex),
                    () => OnAccessorySlotPointerExited(capturedIndex));
            }
        }

        RegisterHoverCallbacks(useActionRoot, OnUseActionHoverEnter, OnUseActionHoverExit);

        _uiWired = true;
    }

    private void RefreshAll()
    {
        BuildEntries();
        ClampPageIndex();
        RefreshSlots();
        RefreshPaging();
        RefreshSortLabel();
        RefreshDetailPanel();
        RefreshActionPanel();
        RefreshAccessorySlots();
        RefreshStatsPanel();
        RefreshEquipSelectionVisuals();
    }

    private void BuildEntries()
    {
        _entries.Clear();

        if (_inventory == null)
            return;

        IReadOnlyList<InventoryItemState> sourceItems = _inventory.Items;
        if (sourceItems == null)
            return;

        for (int i = 0; i < sourceItems.Count; i++)
        {
            InventoryItemState state = sourceItems[i];
            if (state == null || state.quantity <= 0)
                continue;

            string stackId = InventoryService.NormalizeId(state.stackId);
            string itemId = InventoryService.NormalizeId(state.itemId);
            if (string.IsNullOrEmpty(stackId) || string.IsNullOrEmpty(itemId))
                continue;

            _entries.Add(new InventoryViewEntry
            {
                stackId = stackId,
                itemId = itemId,
                state = state,
                definition = _inventory.GetItemDefinition(itemId)
            });
        }

        SortEntries();
    }

    private void SortEntries()
    {
        _entries.Sort(CompareEntriesByAcquisition);
    }

    private static int CompareEntriesByItemId(InventoryViewEntry left, InventoryViewEntry right)
    {
        string leftId = left != null ? InventoryService.NormalizeId(left.itemId) : string.Empty;
        string rightId = right != null ? InventoryService.NormalizeId(right.itemId) : string.Empty;
        int itemCompare = string.Compare(leftId, rightId, StringComparison.Ordinal);
        if (itemCompare != 0)
            return itemCompare;

        int leftOrder = left?.state != null ? left.state.displayOrder : int.MaxValue;
        int rightOrder = right?.state != null ? right.state.displayOrder : int.MaxValue;
        int orderCompare = leftOrder.CompareTo(rightOrder);
        if (orderCompare != 0)
            return orderCompare;

        string leftStackId = left != null ? InventoryService.NormalizeId(left.stackId) : string.Empty;
        string rightStackId = right != null ? InventoryService.NormalizeId(right.stackId) : string.Empty;
        return string.Compare(leftStackId, rightStackId, StringComparison.Ordinal);
    }

    private static int CompareEntriesByAcquisition(InventoryViewEntry left, InventoryViewEntry right)
    {
        int leftOrder = left?.state != null ? left.state.displayOrder : int.MaxValue;
        int rightOrder = right?.state != null ? right.state.displayOrder : int.MaxValue;

        int orderCompare = leftOrder.CompareTo(rightOrder);
        if (orderCompare != 0)
            return orderCompare;

        return CompareEntriesByItemId(left, right);
    }

    private void RefreshSlots()
    {
        if (_slotViews.Count == 0)
            return;

        int slotCapacity = GetSlotCount();
        int pageStart = _currentPageIndex * slotCapacity;

        for (int i = 0; i < _slotViews.Count; i++)
        {
            InventoryViewEntry entry = pageStart + i < _entries.Count ? _entries[pageStart + i] : null;
            ApplySlot(_slotViews[i], entry);
        }
    }

    private static void ApplySlot(InGameInventorySlotView slotView, InventoryViewEntry entry)
    {
        if (slotView == null)
            return;

        if (entry == null)
        {
            slotView.SetItem(null, 0, false, false);
            return;
        }

        Sprite icon = entry.definition != null ? entry.definition.icon : null;
        int quantity = entry.state != null ? Mathf.Max(1, entry.state.quantity) : 1;
        bool isNewItem = entry.state != null && !entry.state.isSeen;
        slotView.SetItem(icon, quantity, true, isNewItem);
    }

    private void RefreshPaging()
    {
        int pageCount = GetPageCount();
        int pageNumber = pageCount <= 0 ? 0 : _currentPageIndex + 1;

        if (pageLabelText != null)
            pageLabelText.text = LocalizeFormat("inventory.page_format", pageLabelFormat, Mathf.Max(1, pageNumber), Mathf.Max(1, pageCount));

        if (previousPageButton != null)
            previousPageButton.interactable = _currentPageIndex > 0;

        if (nextPageButton != null)
            nextPageButton.interactable = _currentPageIndex < pageCount - 1;
    }

    private void RefreshSortLabel()
    {
        if (sortModeLabelText != null)
            sortModeLabelText.text = Localize("inventory.sort_item_id", itemIdSortLabel);
    }

    private void RefreshDetailPanel()
    {
        if (_equipSelectionMode)
        {
            ApplyDetailFromEntry(null);
            return;
        }

        InventoryViewEntry entry = FindDetailEntry();
        ApplyDetailFromEntry(entry);
    }

    private void ApplyDetailFromEntry(InventoryViewEntry entry)
    {
        if (entry == null)
        {
            SetDetailPanelVisible(false);
            if (detailNameText != null)
            {
                detailNameText.text = string.Empty;
                detailNameText.color = _defaultDetailNameColor;
            }
            if (detailDescriptionText != null)
                detailDescriptionText.text = string.Empty;
            return;
        }

        SetDetailPanelVisible(true);
        string displayName = BuildDetailName(entry);
        string description = BuildDescription(entry.definition);

        if (detailNameText != null)
        {
            detailNameText.text = displayName;
            detailNameText.color = ResolveDisplayNameColor(entry.definition);
        }
        if (detailDescriptionText != null)
            detailDescriptionText.text = description;
        ForceDetailPanelLayoutRefresh();
        ApplyDetailPanelPosition(entry);
    }

    private void RefreshActionPanel()
    {
        if (_equipSelectionMode)
        {
            SetUseActionVisible(false);
            return;
        }

        BuildActionPanelActions();
        bool showAction = _primaryAction != null || _secondaryAction != null;
        SetUseActionVisible(showAction);

        if (!showAction)
            return;

        if (useButton != null)
        {
            bool hasPrimary = _primaryAction != null;
            useButton.gameObject.SetActive(hasPrimary);
            useButton.interactable = hasPrimary;
        }

        if (discardButton != null)
        {
            bool hasSecondary = _secondaryAction != null;
            discardButton.gameObject.SetActive(hasSecondary);
            discardButton.interactable = hasSecondary;
        }

        if (useButtonLabel != null)
            useButtonLabel.text = _primaryActionLabel;

        if (discardButtonLabel != null)
            discardButtonLabel.text = _secondaryActionLabel;

        ApplyCurrentActionPanelPosition();
    }

    private void SetUseActionVisible(bool visible)
    {
        if (useActionRoot != null)
        {
            if (useActionRoot.activeSelf != visible)
                useActionRoot.SetActive(visible);
        }
    }

    private void OnSlotPointerEntered(int slotIndex)
    {
        InventoryViewEntry entry = GetEntryForCurrentPageSlot(slotIndex);
        _hoveredStackId = entry != null ? entry.stackId : string.Empty;
        _hoveredAccessorySlotId = string.Empty;
        _useActionHideBlockedUntil = 0f;
        if (entry != null && _inventory != null)
            _inventory.TryMarkStackSeen(entry.stackId);

        if (entry != null && HasInventoryContextActions(entry))
            SetInventoryActionContext(entry.stackId);
        else if (_actionContextKind == ActionContextKind.InventoryStack &&
                 string.Equals(_actionContextId, _hoveredStackId, StringComparison.Ordinal))
            ClearActionPanelContext();

        RefreshDetailPanel();
        RefreshActionPanel();
    }

    private void OnSlotPointerExited(int slotIndex)
    {
        InventoryViewEntry entry = GetEntryForCurrentPageSlot(slotIndex);
        if (entry != null && string.Equals(_hoveredStackId, entry.stackId, StringComparison.Ordinal))
        {
            _hoveredStackId = string.Empty;
            RefreshDetailPanel();
        }

        if (entry != null &&
            _actionContextKind == ActionContextKind.InventoryStack &&
            string.Equals(_actionContextId, entry.stackId, StringComparison.Ordinal))
            _useActionHideBlockedUntil = Time.unscaledTime + useActionHoverExitHideDelay;
    }

    private void OnAccessorySlotPointerEntered(int slotIndex)
    {
        AccessorySlotUiBinding binding = GetAccessorySlotBinding(slotIndex);
        if (binding == null || _equipSelectionMode)
            return;

        string slotId = BuildAccessorySlotId(slotIndex);
        if (_equipment == null || !_equipment.HasEquippedItem(slotId))
        {
            _hoveredAccessorySlotId = string.Empty;
            if (_actionContextKind == ActionContextKind.EquippedSlot &&
                string.Equals(_actionContextId, slotId, StringComparison.Ordinal))
            {
                ClearActionPanelContext();
                RefreshActionPanel();
            }
            return;
        }

        _hoveredStackId = string.Empty;
        _hoveredAccessorySlotId = slotId;
        _useActionHideBlockedUntil = 0f;
        SetEquippedSlotActionContext(slotId);
        RefreshDetailPanel();
        RefreshActionPanel();
    }

    private void OnAccessorySlotPointerExited(int slotIndex)
    {
        string slotId = BuildAccessorySlotId(slotIndex);
        if (!string.IsNullOrEmpty(slotId) && string.Equals(_hoveredAccessorySlotId, slotId, StringComparison.Ordinal))
        {
            _hoveredAccessorySlotId = string.Empty;
            RefreshDetailPanel();
        }

        if (!string.IsNullOrEmpty(slotId) &&
            _actionContextKind == ActionContextKind.EquippedSlot &&
            string.Equals(_actionContextId, slotId, StringComparison.Ordinal))
        {
            _useActionHideBlockedUntil = Time.unscaledTime + useActionHoverExitHideDelay;
        }
    }

    private bool CanUseEntry(InventoryViewEntry entry, out string reason)
    {
        if (entry == null)
        {
            reason = Localize("inventory.no_item_selected", "No item selected.");
            return false;
        }

        if (_inventory == null)
        {
            reason = Localize("inventory.service_unavailable", "Inventory service is unavailable.");
            return false;
        }

        if (entry.definition == null)
        {
            reason = LocalizeFormat(
                "inventory.missing_definition_format",
                "Item definition '{0}' could not be resolved.",
                entry.itemId);
            return false;
        }

        return entry.definition.CanUse(_inventory, out reason);
    }

    private bool CanDiscardEntry(InventoryViewEntry entry, out string reason)
    {
        if (entry == null)
        {
            reason = Localize("inventory.no_item_selected", "No item selected.");
            return false;
        }

        if (_inventory == null)
        {
            reason = Localize("inventory.service_unavailable", "Inventory service is unavailable.");
            return false;
        }

        if (entry.definition == null)
        {
            reason = LocalizeFormat(
                "inventory.missing_definition_format",
                "Item definition '{0}' could not be resolved.",
                entry.itemId);
            return false;
        }

        return entry.definition.CanDiscard(_inventory, out reason);
    }

    private bool CanEquipEntry(InventoryViewEntry entry, out string reason)
    {
        if (entry == null)
        {
            reason = Localize("inventory.no_item_selected", "No item selected.");
            return false;
        }

        if (_equipment == null)
        {
            reason = Localize("inventory.equipment_unavailable", "Equipment service is unavailable.");
            return false;
        }

        if (entry.definition == null)
        {
            reason = LocalizeFormat(
                "inventory.missing_definition_format",
                "Item definition '{0}' could not be resolved.",
                entry.itemId);
            return false;
        }

        if (entry.definition.category != ItemCategory.Accessory)
        {
            reason = Localize("inventory.not_accessory", "Item is not an accessory.");
            return false;
        }

        if (accessorySlotBindings == null || accessorySlotBindings.Length == 0)
        {
            reason = Localize("inventory.no_accessory_slots", "No accessory slots are configured.");
            return false;
        }

        return _equipment.CanEquipDefinition(entry.definition, out reason);
    }

    private InventoryViewEntry GetEntryForCurrentPageSlot(int slotIndex)
    {
        int slotCapacity = GetSlotCount();
        if (slotIndex < 0 || slotIndex >= slotCapacity)
            return null;

        int entryIndex = _currentPageIndex * slotCapacity + slotIndex;
        if (entryIndex < 0 || entryIndex >= _entries.Count)
            return null;

        return _entries[entryIndex];
    }

    private InventoryViewEntry FindEntryById(string itemId)
    {
        string normalized = InventoryService.NormalizeId(itemId);
        if (string.IsNullOrEmpty(normalized))
            return null;

        for (int i = 0; i < _entries.Count; i++)
        {
            InventoryViewEntry entry = _entries[i];
            if (entry != null && string.Equals(entry.stackId, normalized, StringComparison.Ordinal))
                return entry;
        }

        return null;
    }

    private int GetSlotCount()
    {
        return _slotViews.Count > 0 ? _slotViews.Count : Mathf.Max(1, slotCount);
    }

    private int GetPageCount()
    {
        int slotCapacity = GetSlotCount();
        int dynamicPageCount = Mathf.Max(1, Mathf.CeilToInt(_entries.Count / (float)slotCapacity));
        return Mathf.Max(Mathf.Max(1, basePageCount), dynamicPageCount);
    }

    private void ClampPageIndex()
    {
        int pageCount = GetPageCount();
        _currentPageIndex = Mathf.Clamp(_currentPageIndex, 0, Mathf.Max(0, pageCount - 1));
    }

    private string BuildDescription(ItemDefinitionSO definition)
    {
        if (definition == null)
            return Localize("inventory.missing_item_definition", "Missing item definition.");

        string summary = definition.GetSummary();
        string description = definition.GetDetailedDescription();
        if (!string.IsNullOrWhiteSpace(summary) && !string.IsNullOrWhiteSpace(description))
            return summary + "\n\n" + description;

        if (!string.IsNullOrWhiteSpace(description))
            return description;

        if (!string.IsNullOrWhiteSpace(summary))
            return summary;

        return Localize("inventory.no_description", "No description.");
    }

    private static string BuildDetailName(InventoryViewEntry entry)
    {
        if (entry == null)
            return string.Empty;

        string displayName = entry.definition != null ? entry.definition.GetDisplayName() : entry.itemId;
        int quantity = entry.state != null ? Mathf.Max(1, entry.state.quantity) : 1;
        if (quantity <= 1)
            return displayName;

        return GameLocalizationService.Instance.Format("inventory.detail.quantity_format", "{0} x{1}", displayName, quantity);
    }

    private Color ResolveDisplayNameColor(ItemDefinitionSO definition)
    {
        if (_inventory != null &&
            definition != null &&
            _inventory.TryGetItemQuality(definition, out ItemQualityDefinition quality) &&
            quality != null)
        {
            return quality.displayNameColor;
        }

        return _defaultDetailNameColor;
    }

    private void SetStatus(string value)
    {
        if (statusText != null)
            statusText.text = value ?? string.Empty;
    }

    private void EnsureStatRows()
    {
        int desiredCount = statRowDefinitions != null ? statRowDefinitions.Length : 0;
        if (_statRowViews.Count == desiredCount && AreStatRowsValid())
            return;

        ClearStatRows();
        if (statsRoot == null || statRowPrefabObject == null || desiredCount <= 0)
            return;

        for (int i = 0; i < desiredCount; i++)
        {
            GameObject rowObject = Instantiate(statRowPrefabObject, statsRoot);
            rowObject.name = $"{statRowPrefabObject.name}_{i + 1:00}";
            InGameInventoryStatRowView rowView = rowObject.GetComponent<InGameInventoryStatRowView>();
            if (rowView == null)
                rowView = rowObject.GetComponentInChildren<InGameInventoryStatRowView>(true);

            if (rowView == null)
            {
                Debug.LogWarning($"[InventoryUI] Stat row prefab '{statRowPrefabObject.name}' is missing InGameInventoryStatRowView.", this);
                if (Application.isPlaying)
                    Destroy(rowObject);
                else
                    DestroyImmediate(rowObject);
                continue;
            }

            _statRowViews.Add(rowView);
        }
    }

    private bool AreStatRowsValid()
    {
        for (int i = 0; i < _statRowViews.Count; i++)
        {
            if (_statRowViews[i] == null)
                return false;
        }

        return true;
    }

    private void ClearStatRows()
    {
        for (int i = 0; i < _statRowViews.Count; i++)
        {
            InGameInventoryStatRowView rowView = _statRowViews[i];
            if (rowView == null)
                continue;

            if (Application.isPlaying)
                Destroy(rowView.gameObject);
            else
                DestroyImmediate(rowView.gameObject);
        }

        _statRowViews.Clear();
    }

    private void ForceDetailPanelLayoutRefresh()
    {
        RectTransform detailRootRect = detailPanelRoot != null ? detailPanelRoot.transform as RectTransform : null;
        if (detailRootRect == null)
            return;

        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(detailRootRect);
        Canvas.ForceUpdateCanvases();
    }

    private void CaptureDetailPanelBasePosition()
    {
        RectTransform rect = ResolveDetailPanelRect();
        if (rect == null || _detailPanelBaseCaptured)
            return;

        _detailPanelBaseAnchoredPosition = rect.anchoredPosition;
        _detailPanelBaseCaptured = true;
    }

    private void CaptureUseActionBasePosition()
    {
        RectTransform rect = ResolveUseActionRect();
        if (rect == null || _useActionBaseCaptured)
            return;

        _useActionBaseAnchoredPosition = rect.anchoredPosition;
        _useActionBaseCaptured = true;
    }

    private void RefreshAccessorySlots()
    {
        ItemDefinitionSO pendingDefinition = GetPendingEquipDefinition();
        if (_equipSelectionMode && pendingDefinition == null)
            ExitEquipSelection(showCancelledStatus: false);

        if (accessorySlotBindings == null || _equipment == null)
            return;

        bool selectedButtonSet = false;
        for (int i = 0; i < accessorySlotBindings.Length; i++)
        {
            AccessorySlotUiBinding binding = accessorySlotBindings[i];
            if (binding == null)
                continue;

            string slotId = BuildAccessorySlotId(i);
            ItemDefinitionSO equippedDefinition = _equipment.GetEquippedItemDefinition(slotId);
            if (binding.iconImage != null)
            {
                binding.iconImage.sprite = equippedDefinition != null ? equippedDefinition.icon : null;
                binding.iconImage.enabled = equippedDefinition != null && equippedDefinition.icon != null;
            }

            bool compatible = _equipSelectionMode &&
                              pendingDefinition != null &&
                              _equipment.CanEquipDefinition(pendingDefinition, out _);

            if (binding.button != null)
            {
                binding.button.interactable = compatible;
                if (compatible && !selectedButtonSet && EventSystem.current != null)
                {
                    EventSystem.current.SetSelectedGameObject(binding.button.gameObject);
                    selectedButtonSet = true;
                }
            }
        }
    }

    private void RefreshStatsPanel()
    {
        if (_statRowViews.Count == 0 || statRowDefinitions == null)
            return;

        PlayerRuntimeStats stats = _boundStatController != null
            ? _boundStatController.CreateSnapshot()
            : (_boundPlayer != null ? _boundPlayer.Context?.Stats : null);
        float maxHealth = _boundStatController != null
            ? _boundStatController.GetValue(PlayerStatModifierId.MaxHealth)
            : (_boundHealthSource != null ? _boundHealthSource.MaxHealth : 0f);

        for (int i = 0; i < _statRowViews.Count && i < statRowDefinitions.Length; i++)
        {
            InGameInventoryStatRowView rowView = _statRowViews[i];
            StatRowDefinition definition = statRowDefinitions[i];
            if (rowView == null || definition == null)
                continue;

            rowView.SetTexts(
                string.IsNullOrWhiteSpace(definition.label) ? definition.statId.ToString() : definition.label,
                BuildStatValue(definition, stats, maxHealth));
        }
    }

    private void RefreshEquipSelectionVisuals()
    {
        SetEquipSelectionOverlayActive(_equipSelectionMode);
    }

    private void SetEquipSelectionOverlayActive(bool active)
    {
        if (equipSelectionOverlay == null)
            return;

        Color color = equipSelectionOverlay.color;
        color.a = active ? equipSelectionOverlayAlpha : 0f;
        equipSelectionOverlay.color = color;
        equipSelectionOverlay.raycastTarget = active;
    }

    private void EnterEquipSelection(string stackId)
    {
        _pendingEquipStackId = InventoryService.NormalizeId(stackId);
        _equipSelectionMode = !string.IsNullOrEmpty(_pendingEquipStackId);
        _hoveredStackId = string.Empty;
        _hoveredAccessorySlotId = string.Empty;
        MoveAccessorySlotsToCurrentEquipLayer();
        ClearActionPanelContext();
        ApplyDetailFromEntry(null);
        RefreshAccessorySlots();
        RefreshEquipSelectionVisuals();
    }

    private void ExitEquipSelection(bool showCancelledStatus)
    {
        if (!_equipSelectionMode && string.IsNullOrEmpty(_pendingEquipStackId))
            return;

        _equipSelectionMode = false;
        _pendingEquipStackId = string.Empty;
        MoveAccessorySlotsToCurrentEquipLayer();
        RefreshAccessorySlots();
        RefreshEquipSelectionVisuals();
        RefreshActionPanel();

        if (showCancelledStatus)
            SetStatus(Localize("inventory.equip_cancelled", equipCancelledStatus));
    }

    private ItemDefinitionSO GetPendingEquipDefinition()
    {
        InventoryViewEntry entry = FindEntryById(_pendingEquipStackId);
        return entry != null ? entry.definition : null;
    }

    private void OnAccessorySlotClicked(int slotIndex)
    {
        AccessorySlotUiBinding binding = GetAccessorySlotBinding(slotIndex);
        if (binding == null)
            return;

        if (!_equipSelectionMode || _equipment == null)
            return;

        ItemDefinitionSO pendingDefinition = GetPendingEquipDefinition();
        if (pendingDefinition == null)
        {
            ExitEquipSelection(showCancelledStatus: false);
            return;
        }

        if (!_equipment.TryEquipFromInventory(_pendingEquipStackId, BuildAccessorySlotId(slotIndex), out string reason))
        {
            SetStatus(reason);
            return;
        }

        string equippedName = pendingDefinition.GetDisplayName();
        ExitEquipSelection(showCancelledStatus: false);
        SetStatus(LocalizeFormat("inventory.equipped_format", equippedStatusFormat, equippedName));
        RefreshAll();
    }

    private void MoveAccessorySlotsToCurrentEquipLayer()
    {
        if (accessorySlotsRoot == null)
            return;

        RectTransform targetParent = _equipSelectionMode ? accessorySlotsFocusParent : accessorySlotsNormalParent;
        if (targetParent == null || accessorySlotsRoot.parent == targetParent)
            return;

        accessorySlotsRoot.SetParent(targetParent, worldPositionStays: false);
        accessorySlotsRoot.SetAsLastSibling();
    }

    private InventoryViewEntry FindDetailEntry()
    {
        InventoryViewEntry entry = FindEntryById(_hoveredStackId);
        if (entry != null)
            return entry;

        if (_equipment == null)
            return null;

        string slotId = InventoryService.NormalizeId(_hoveredAccessorySlotId);
        if (string.IsNullOrEmpty(slotId))
            return null;

        ItemDefinitionSO definition = _equipment.GetEquippedItemDefinition(slotId);
        if (definition == null)
            return null;

        return new InventoryViewEntry
        {
            stackId = slotId,
            itemId = definition.itemId,
            definition = definition,
            state = null
        };
    }

    private void BuildActionPanelActions()
    {
        _primaryAction = null;
        _primaryActionLabel = string.Empty;
        _secondaryAction = null;
        _secondaryActionLabel = string.Empty;

        switch (_actionContextKind)
        {
            case ActionContextKind.InventoryStack:
            {
                InventoryViewEntry entry = FindEntryById(_actionContextId);
                if (entry == null)
                {
                    ClearActionPanelContext();
                    return;
                }

                if (TryBuildPrimaryInventoryAction(entry, out Action primaryAction, out string primaryLabel))
                {
                    _primaryAction = primaryAction;
                    _primaryActionLabel = primaryLabel;
                }

                if (TryBuildSecondaryInventoryAction(entry, out Action secondaryAction, out string secondaryLabel))
                {
                    _secondaryAction = secondaryAction;
                    _secondaryActionLabel = secondaryLabel;
                }

                if (_primaryAction == null && _secondaryAction == null)
                    ClearActionPanelContext();
                break;
            }
            case ActionContextKind.EquippedSlot:
            {
                string slotId = InventoryService.NormalizeId(_actionContextId);
                if (!_equipment.HasEquippedItem(slotId))
                {
                    ClearActionPanelContext();
                    return;
                }

                _primaryAction = () => ExecuteUnequip(slotId);
                _primaryActionLabel = GetUnequipLabel();
                break;
            }
            default:
                ClearActionPanelContext();
                break;
        }
    }

    private bool TryBuildPrimaryInventoryAction(InventoryViewEntry entry, out Action action, out string label)
    {
        action = null;
        label = string.Empty;
        if (entry == null)
            return false;

        if (CanEquipEntry(entry, out _))
        {
            string stackId = entry.stackId;
            action = () => BeginEquipFromEntry(stackId);
            label = GetEquipLabel();
            return true;
        }

        if (CanUseEntry(entry, out _))
        {
            string stackId = entry.stackId;
            action = () => ExecuteUseStack(stackId);
            label = entry.definition is SkillBookItemSO ? GetReadLabel() : GetUseLabel();
            return true;
        }

        return false;
    }

    private bool TryBuildSecondaryInventoryAction(InventoryViewEntry entry, out Action action, out string label)
    {
        action = null;
        label = string.Empty;
        if (entry == null)
            return false;

        if (!CanDiscardEntry(entry, out _))
            return false;

        string stackId = entry.stackId;
        action = () => ExecuteDiscardStack(stackId);
        label = GetDiscardLabel();
        return true;
    }

    private void ExecuteUseStack(string stackId)
    {
        InventoryViewEntry entry = FindEntryById(stackId);
        if (entry == null || _inventory == null)
        {
            ClearActionPanelContext();
            SetUseActionVisible(false);
            return;
        }

        ClearActionPanelContext();
        SetUseActionVisible(false);

        if (_inventory.TryUseItemStack(entry.stackId, out string reason))
        {
            string itemName = entry.definition != null ? entry.definition.GetDisplayName() : entry.itemId;
            SetStatus(LocalizeFormat("inventory.used_format", usedStatusFormat, itemName));
            RefreshAll();
            return;
        }

        SetStatus(reason);
        SetInventoryActionContext(entry.stackId);
        RefreshActionPanel();
    }

    private void BeginEquipFromEntry(string stackId)
    {
        InventoryViewEntry entry = FindEntryById(stackId);
        if (entry == null)
        {
            ClearActionPanelContext();
            SetUseActionVisible(false);
            return;
        }

        if (!CanEquipEntry(entry, out string reason))
        {
            SetStatus(reason);
            SetInventoryActionContext(entry.stackId);
            RefreshActionPanel();
            return;
        }

        ClearActionPanelContext();
        EnterEquipSelection(entry.stackId);
    }

    private void ExecuteDiscardStack(string stackId)
    {
        InventoryViewEntry entry = FindEntryById(stackId);
        if (entry == null || _inventory == null)
        {
            ClearActionPanelContext();
            SetUseActionVisible(false);
            return;
        }

        ClearActionPanelContext();
        SetUseActionVisible(false);

        if (_inventory.TryDiscardItemStack(entry.stackId, out string reason))
        {
            string itemName = entry.definition != null ? entry.definition.GetDisplayName() : entry.itemId;
            SetStatus(LocalizeFormat("inventory.discarded_format", discardedStatusFormat, itemName));
            RefreshAll();
            return;
        }

        SetStatus(reason);
        SetInventoryActionContext(entry.stackId);
        RefreshActionPanel();
    }

    private void ExecuteUnequip(string slotId)
    {
        if (_equipment == null)
        {
            ClearActionPanelContext();
            SetUseActionVisible(false);
            return;
        }

        string normalizedSlotId = InventoryService.NormalizeId(slotId);
        if (!_equipment.TryUnequipToInventory(normalizedSlotId, out string reason))
        {
            SetStatus(reason);
            SetEquippedSlotActionContext(normalizedSlotId);
            RefreshActionPanel();
            return;
        }

        ClearActionPanelContext();
        SetUseActionVisible(false);
        SetStatus(GetUnequipLabel());
        RefreshAll();
    }

    private void ApplyCurrentActionPanelPosition()
    {
        switch (_actionContextKind)
        {
            case ActionContextKind.InventoryStack:
            {
                InventoryViewEntry entry = FindEntryById(_actionContextId);
                ApplyUseActionPosition(entry);
                break;
            }
            case ActionContextKind.EquippedSlot:
                ApplyUseActionPosition(_actionContextId);
                break;
            default:
                ApplyUseActionPosition((InventoryViewEntry)null);
                break;
        }
    }

    private void ApplyUseActionPosition(string accessorySlotId)
    {
        RectTransform rect = ResolveUseActionRect();
        if (rect == null)
            return;

        if (!_useActionBaseCaptured)
        {
            _useActionBaseAnchoredPosition = rect.anchoredPosition;
            _useActionBaseCaptured = true;
        }

        RectTransform parentRect = rect.parent as RectTransform;
        if (string.IsNullOrEmpty(accessorySlotId) ||
            parentRect == null ||
            !TryGetAccessorySlotAnchorPosition(accessorySlotId, parentRect, out Vector2 anchoredPosition))
        {
            rect.anchoredPosition = _useActionBaseAnchoredPosition + useActionOffset;
            return;
        }

        rect.anchoredPosition = anchoredPosition + useActionOffset;
    }

    private void SetInventoryActionContext(string stackId)
    {
        _actionContextKind = ActionContextKind.InventoryStack;
        _actionContextId = InventoryService.NormalizeId(stackId);
    }

    private void SetEquippedSlotActionContext(string slotId)
    {
        _actionContextKind = ActionContextKind.EquippedSlot;
        _actionContextId = InventoryService.NormalizeId(slotId);
    }

    private void ClearActionPanelContext()
    {
        _actionContextKind = ActionContextKind.None;
        _actionContextId = string.Empty;
        _primaryAction = null;
        _primaryActionLabel = string.Empty;
        _secondaryAction = null;
        _secondaryActionLabel = string.Empty;
        _pointerInsideUseAction = false;
        _useActionHideBlockedUntil = 0f;
        SetUseActionVisible(false);
    }

    private bool HasInventoryContextActions(InventoryViewEntry entry)
    {
        return TryBuildPrimaryInventoryAction(entry, out _, out _) ||
               TryBuildSecondaryInventoryAction(entry, out _, out _);
    }

    private bool IsCurrentActionContextValid()
    {
        return _actionContextKind switch
        {
            ActionContextKind.InventoryStack => FindEntryById(_actionContextId) != null,
            ActionContextKind.EquippedSlot => _equipment != null && _equipment.HasEquippedItem(_actionContextId),
            _ => false
        };
    }

    private bool IsPointerInsideContextOrigin()
    {
        return _actionContextKind switch
        {
            ActionContextKind.InventoryStack => IsPointerInsideInventoryContextSlot(),
            ActionContextKind.EquippedSlot => IsPointerInsideAccessoryContextSlot(),
            _ => false
        };
    }

    private bool IsPointerInsideInventoryContextSlot()
    {
        InventoryViewEntry entry = FindEntryById(_actionContextId);
        if (entry == null)
            return false;

        int slotIndex = FindCurrentPageSlotIndex(entry.stackId);
        if (slotIndex < 0 || slotIndex >= _slotViews.Count)
            return false;

        InGameInventorySlotView slotView = _slotViews[slotIndex];
        RectTransform slotRect = slotView != null ? slotView.transform as RectTransform : null;
        return RectContainsPointer(slotRect);
    }

    private bool IsPointerInsideAccessoryContextSlot()
    {
        AccessorySlotUiBinding binding = FindAccessorySlotBinding(_actionContextId);
        if (binding == null || binding.button == null)
            return false;

        RectTransform slotRect = binding.button.transform as RectTransform;
        return RectContainsPointer(slotRect);
    }

    private AccessorySlotUiBinding FindAccessorySlotBinding(string slotId)
    {
        if (!TryGetAccessorySlotIndex(slotId, out int slotIndex))
            return null;

        return GetAccessorySlotBinding(slotIndex);
    }

    private bool TryGetAccessorySlotAnchorPosition(string slotId, RectTransform parentRect, out Vector2 anchoredPosition)
    {
        anchoredPosition = default;
        AccessorySlotUiBinding binding = FindAccessorySlotBinding(slotId);
        if (binding == null || binding.button == null || parentRect == null)
            return false;

        RectTransform slotRect = binding.button.transform as RectTransform;
        if (slotRect == null)
            return false;

        Canvas canvas = parentRect.GetComponentInParent<Canvas>();
        Camera eventCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(eventCamera, slotRect.TransformPoint(slotRect.rect.center));
        return RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRect, screenPoint, eventCamera, out anchoredPosition);
    }

    private AccessorySlotUiBinding GetAccessorySlotBinding(int slotIndex)
    {
        if (accessorySlotBindings == null || slotIndex < 0 || slotIndex >= accessorySlotBindings.Length)
            return null;

        return accessorySlotBindings[slotIndex];
    }

    private static string BuildAccessorySlotId(int slotIndex)
    {
        return PlayerEquipmentController.BuildAccessorySlotId(slotIndex);
    }

    private static bool TryGetAccessorySlotIndex(string slotId, out int slotIndex)
    {
        slotIndex = -1;
        string normalized = InventoryService.NormalizeId(slotId);
        const string prefix = "accessory_slot_";
        if (string.IsNullOrEmpty(normalized) || !normalized.StartsWith(prefix, StringComparison.Ordinal))
            return false;

        return int.TryParse(normalized.Substring(prefix.Length), out slotIndex) && slotIndex >= 0;
    }

    private string BuildStatValue(StatRowDefinition definition, PlayerRuntimeStats stats, float maxHealth)
    {
        if (definition == null)
            return string.Empty;

        switch (definition.statId)
        {
            case PlayerStatDisplayId.MaxHealth:
                return maxHealth > 0f ? FormatStatValue(maxHealth, definition.format) : "--";
        }

        if (stats == null)
            return "--";

        return definition.statId switch
        {
            PlayerStatDisplayId.RunSpeed => FormatStatValue(stats.RunSpeed, definition.format),
            PlayerStatDisplayId.DashSpeed => FormatStatValue(stats.DashSpeed, definition.format),
            _ => "--"
        };
    }

    private static string FormatStatValue(float value, string format)
    {
        if (string.IsNullOrWhiteSpace(format))
            return value.ToString("0.##");

        try
        {
            return string.Format(format, value);
        }
        catch (FormatException)
        {
            return value.ToString("0.##");
        }
    }

    private RectTransform ResolveDetailPanelRect()
    {
        if (detailPanelRect != null)
            return detailPanelRect;

        detailPanelRect = detailPanelRoot != null ? detailPanelRoot.transform as RectTransform : null;
        return detailPanelRect;
    }

    private RectTransform ResolveUseActionRect()
    {
        if (useActionRect != null)
            return useActionRect;

        useActionRect = useActionRoot != null ? useActionRoot.transform as RectTransform : null;
        return useActionRect;
    }

    private void ConfigureDetailPanelRaycastBehavior()
    {
        if (!ignoreDetailPanelRaycasts || detailPanelRoot == null)
            return;

        CanvasGroup canvasGroup = detailPanelRoot.GetComponent<CanvasGroup>();
        if (canvasGroup == null)
            canvasGroup = detailPanelRoot.AddComponent<CanvasGroup>();

        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = false;

        Graphic[] graphics = detailPanelRoot.GetComponentsInChildren<Graphic>(true);
        for (int i = 0; i < graphics.Length; i++)
        {
            if (graphics[i] != null)
                graphics[i].raycastTarget = false;
        }
    }

    private void SetDetailPanelVisible(bool visible)
    {
        if (detailPanelRoot != null && detailPanelRoot.activeSelf != visible)
            detailPanelRoot.SetActive(visible);
    }

    private void ApplyDetailPanelPosition(InventoryViewEntry entry)
    {
        RectTransform rect = ResolveDetailPanelRect();
        if (rect == null)
            return;

        if (!_detailPanelBaseCaptured)
        {
            _detailPanelBaseAnchoredPosition = rect.anchoredPosition;
            _detailPanelBaseCaptured = true;
        }

        RectTransform parentRect = rect.parent as RectTransform;
        if (entry == null || parentRect == null || !TryGetDetailAnchorPosition(entry, parentRect, out Vector2 anchoredPosition))
        {
            rect.anchoredPosition = _detailPanelBaseAnchoredPosition + detailPanelOffset;
            return;
        }

        rect.anchoredPosition = anchoredPosition + detailPanelOffset;
    }

    private void ApplyUseActionPosition(InventoryViewEntry entry)
    {
        RectTransform rect = ResolveUseActionRect();
        if (rect == null)
            return;

        if (!_useActionBaseCaptured)
        {
            _useActionBaseAnchoredPosition = rect.anchoredPosition;
            _useActionBaseCaptured = true;
        }

        RectTransform parentRect = rect.parent as RectTransform;
        if (entry == null || parentRect == null || !TryGetSlotAnchorPosition(entry, parentRect, out Vector2 anchoredPosition))
        {
            rect.anchoredPosition = _useActionBaseAnchoredPosition + useActionOffset;
            return;
        }

        rect.anchoredPosition = anchoredPosition + useActionOffset;
    }

    private void UpdateUseActionHoverVisibility()
    {
        if (!IsUseActionContextActive())
            return;

        if (Time.unscaledTime < _useActionHideBlockedUntil)
            return;

        if (!IsCurrentActionContextValid())
        {
            ClearActionPanelContext();
            return;
        }

        if (IsPointerInsideContextOrigin() || IsPointerInsideUseAction())
            return;

        ClearActionPanelContext();
    }

    private bool IsUseActionContextActive()
    {
        bool actionVisible = useActionRoot != null && useActionRoot.activeInHierarchy;
        return _actionContextKind != ActionContextKind.None || actionVisible || _pointerInsideUseAction;
    }

    private bool IsPointerInsideUseAction()
    {
        if (_pointerInsideUseAction)
            return true;

        RectTransform rect = ResolveUseActionRect();
        return RectContainsPointer(rect);
    }

    private static bool RectContainsPointer(RectTransform rect)
    {
        if (rect == null || !rect.gameObject.activeInHierarchy)
            return false;

        Canvas canvas = rect.GetComponentInParent<Canvas>();
        Camera eventCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? canvas.worldCamera
            : null;

        Vector2 screenPoint = GetPointerScreenPosition();
        if (float.IsNaN(screenPoint.x) || float.IsNaN(screenPoint.y))
            return false;

        return RectTransformUtility.RectangleContainsScreenPoint(rect, screenPoint, eventCamera);
    }

    private static Vector2 GetPointerScreenPosition()
    {
#if ENABLE_INPUT_SYSTEM
        if (Pointer.current != null)
            return Pointer.current.position.ReadValue();
#endif
        return Input.mousePosition;
    }

    private void OnUseActionHoverEnter()
    {
        _pointerInsideUseAction = true;
        _useActionHideBlockedUntil = 0f;
    }

    private void OnUseActionHoverExit()
    {
        _pointerInsideUseAction = false;
        _useActionHideBlockedUntil = Time.unscaledTime + useActionHoverExitHideDelay;
    }

    private static void RegisterHoverCallbacks(GameObject target, Action onEnter, Action onExit)
    {
        if (target == null)
            return;

        PointerHoverRelay relay = target.GetComponent<PointerHoverRelay>();
        if (relay == null)
            relay = target.AddComponent<PointerHoverRelay>();

        if (onEnter != null)
            relay.PointerEntered += onEnter;
        if (onExit != null)
            relay.PointerExited += onExit;
    }

    private bool TryGetDetailAnchorPosition(InventoryViewEntry entry, RectTransform parentRect, out Vector2 anchoredPosition)
    {
        anchoredPosition = default;
        if (entry == null || parentRect == null)
            return false;

        if (TryGetAccessorySlotIndex(entry.stackId, out _))
            return TryGetAccessorySlotAnchorPosition(entry.stackId, parentRect, out anchoredPosition);

        return TryGetSlotAnchorPosition(entry, parentRect, out anchoredPosition);
    }

    private bool TryGetSlotAnchorPosition(InventoryViewEntry entry, RectTransform parentRect, out Vector2 anchoredPosition)
    {
        anchoredPosition = default;
        if (entry == null || parentRect == null)
            return false;

        int slotIndex = FindCurrentPageSlotIndex(entry.stackId);
        if (slotIndex < 0 || slotIndex >= _slotViews.Count)
            return false;

        InGameInventorySlotView slotView = _slotViews[slotIndex];
        if (slotView == null)
            return false;

        RectTransform slotRect = slotView.transform as RectTransform;
        if (slotRect == null)
            return false;

        Canvas canvas = parentRect.GetComponentInParent<Canvas>();
        Camera eventCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(eventCamera, slotRect.TransformPoint(slotRect.rect.center));
        return RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRect, screenPoint, eventCamera, out anchoredPosition);
    }

    private int FindCurrentPageSlotIndex(string stackId)
    {
        string normalized = InventoryService.NormalizeId(stackId);
        if (string.IsNullOrEmpty(normalized))
            return -1;

        int slotCapacity = GetSlotCount();
        int pageStart = _currentPageIndex * slotCapacity;
        for (int i = 0; i < slotCapacity; i++)
        {
            int entryIndex = pageStart + i;
            if (entryIndex < 0 || entryIndex >= _entries.Count)
                break;

            InventoryViewEntry entry = _entries[entryIndex];
            if (entry != null && string.Equals(entry.stackId, normalized, StringComparison.Ordinal))
                return i;
        }

        return -1;
    }

    private void OnLanguageChanged(GameLanguage _)
    {
        RefreshAll();
    }

    private string GetUseLabel() => Localize("inventory.use", defaultUseButtonLabel);
    private string GetReadLabel() => Localize("inventory.read", skillBookUseButtonLabel);
    private string GetEquipLabel() => Localize("inventory.equip", defaultEquipButtonLabel);
    private string GetDiscardLabel() => Localize("inventory.discard", defaultDiscardButtonLabel);
    private string GetUnequipLabel() => Localize("inventory.unequip", defaultUnequipButtonLabel);

    private static string Localize(string key, string fallback)
    {
        return GameLocalizationService.Instance.Get(key, fallback);
    }

    private static string LocalizeFormat(string key, string fallback, params object[] args)
    {
        return GameLocalizationService.Instance.Format(key, fallback, args);
    }
}
