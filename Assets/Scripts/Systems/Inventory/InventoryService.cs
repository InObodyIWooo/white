using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class InventoryService : MonoBehaviour
{
    [SerializeField] private bool autoLoadStateFromSelectedSlot = true;
    [SerializeField] private bool autoSaveStateToSelectedSlot = true;
    [SerializeField] private ItemRegistrySO itemRegistry;
    [SerializeField] private ItemDefinitionSO[] registeredItems;
    [SerializeField] private List<InventoryItemState> items = new();

    public static InventoryService Instance
    {
        get
        {
            if (_instance != null)
                return _instance;

            _instance = FindObjectOfType<InventoryService>(true);
            if (_instance != null)
                return _instance;

            GameObject go = new GameObject(nameof(InventoryService));
            _instance = go.AddComponent<InventoryService>();
            return _instance;
        }
    }

    public static bool HasInstance => _instance != null;

    public event Action InventoryChanged;
    public event Action<SkillBookItemSO> SkillBookRead;

    public IReadOnlyList<InventoryItemState> Items
    {
        get
        {
            InitializeIfNeeded();
            return items;
        }
    }

    public IReadOnlyCollection<string> GrantedPermitIds
    {
        get
        {
            InitializeIfNeeded();
            return _grantedPermitIds;
        }
    }

    private static InventoryService _instance;

    private readonly Dictionary<string, ItemDefinitionSO> _definitionsById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SkillBookItemSO> _skillBooksByPermitId = new(StringComparer.Ordinal);
    private readonly HashSet<string> _grantedPermitIds = new(StringComparer.Ordinal);

    private GameSaveService _boundSaveService;
    private bool _initialized;
    private bool _isInitializing;
    private bool _isApplyingState;
    private int _nextDisplayOrder;
    private int _lastSyncedSlotIndex = -1;
    private string _lastSyncedStateJson = string.Empty;

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);
        InitializeIfNeeded();
    }

    public void EnsureInitialized()
    {
        InitializeIfNeeded();
    }

    private void OnEnable()
    {
        BindSaveService(ResolveSaveService());
    }

    private void OnDisable()
    {
        BindSaveService(null);
    }

    private void OnDestroy()
    {
        BindSaveService(null);
        if (_instance == this)
            _instance = null;
    }

    public void RebuildDefinitions()
    {
        InitializeIfNeeded();
        RebuildDefinitionIndex();
        ApplyState(notifyStateChanged: true, saveState: false);
    }

    public bool ContainsItem(string itemId)
    {
        InitializeIfNeeded();

        string normalized = NormalizeId(itemId);
        if (string.IsNullOrEmpty(normalized))
            return false;

        for (int i = 0; i < items.Count; i++)
        {
            InventoryItemState state = items[i];
            if (state == null || state.quantity <= 0)
                continue;
            if (string.Equals(NormalizeId(state.itemId), normalized, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    public bool ContainsOwnedItem(string itemId, PlayerEquipmentController equipmentController = null, string ignoreEquippedSlotId = null)
    {
        InitializeIfNeeded();

        string normalized = NormalizeId(itemId);
        if (string.IsNullOrEmpty(normalized))
            return false;

        if (ContainsItem(normalized))
            return true;

        return equipmentController != null &&
               equipmentController.ContainsEquippedItemId(normalized, ignoreEquippedSlotId);
    }

    public int GetItemQuantity(string itemId)
    {
        InitializeIfNeeded();

        string normalized = NormalizeId(itemId);
        if (string.IsNullOrEmpty(normalized))
            return 0;

        int total = 0;
        for (int i = 0; i < items.Count; i++)
        {
            InventoryItemState state = items[i];
            if (state == null || state.quantity <= 0)
                continue;
            if (string.Equals(NormalizeId(state.itemId), normalized, StringComparison.Ordinal))
                total += Mathf.Max(0, state.quantity);
        }

        return total;
    }

    public bool IsItemRead(string itemId)
    {
        InitializeIfNeeded();

        string normalized = NormalizeId(itemId);
        if (string.IsNullOrEmpty(normalized))
            return false;

        for (int i = 0; i < items.Count; i++)
        {
            InventoryItemState state = items[i];
            if (state == null || state.quantity <= 0)
                continue;
            if (string.Equals(NormalizeId(state.itemId), normalized, StringComparison.Ordinal) && state.isRead)
                return true;
        }

        return false;
    }

    public bool IsItemSeen(string itemId)
    {
        InitializeIfNeeded();

        string normalized = NormalizeId(itemId);
        if (string.IsNullOrEmpty(normalized))
            return false;

        bool found = false;
        for (int i = 0; i < items.Count; i++)
        {
            InventoryItemState state = items[i];
            if (state == null || state.quantity <= 0)
                continue;
            if (!string.Equals(NormalizeId(state.itemId), normalized, StringComparison.Ordinal))
                continue;

            found = true;
            if (!state.isSeen)
                return false;
        }

        return found;
    }

    public bool TryMarkItemSeen(string itemId)
    {
        InitializeIfNeeded();

        string normalized = NormalizeId(itemId);
        if (string.IsNullOrEmpty(normalized))
            return false;

        bool changed = false;
        for (int i = 0; i < items.Count; i++)
        {
            InventoryItemState state = items[i];
            if (state == null || state.quantity <= 0 || state.isSeen)
                continue;
            if (!string.Equals(NormalizeId(state.itemId), normalized, StringComparison.Ordinal))
                continue;

            state.isSeen = true;
            changed = true;
        }

        if (!changed)
            return false;

        ApplyState(notifyStateChanged: true, saveState: false);
        return true;
    }

    public bool TryMarkStackSeen(string stackId)
    {
        InitializeIfNeeded();

        InventoryItemState state = FindStateByStackId(stackId);
        if (state == null || state.quantity <= 0 || state.isSeen)
            return false;

        state.isSeen = true;
        ApplyState(notifyStateChanged: true, saveState: false);
        return true;
    }

    public bool HasPermit(string permitId)
    {
        InitializeIfNeeded();

        string id = NormalizeId(permitId);
        return !string.IsNullOrEmpty(id) && _grantedPermitIds.Contains(id);
    }

    public ItemDefinitionSO GetItemDefinition(string itemId)
    {
        InitializeIfNeeded();

        string id = NormalizeId(itemId);
        if (string.IsNullOrEmpty(id))
            return null;

        _definitionsById.TryGetValue(id, out ItemDefinitionSO definition);
        return definition;
    }

    public bool TryGetItemQuality(ItemDefinitionSO itemDefinition, out ItemQualityDefinition quality)
    {
        InitializeIfNeeded();

        if (itemDefinition == null || itemRegistry == null)
        {
            quality = null;
            return false;
        }

        return itemRegistry.TryGetQuality(itemDefinition.qualityId, out quality) && quality != null;
    }

    public bool TryGetSkillBookForPermit(string permitId, out SkillBookItemSO book)
    {
        InitializeIfNeeded();

        string id = NormalizeId(permitId);
        if (string.IsNullOrEmpty(id))
        {
            book = null;
            return false;
        }

        return _skillBooksByPermitId.TryGetValue(id, out book) && book != null;
    }

    public string GetPermitRequirementLabel(string permitId)
    {
        InitializeIfNeeded();

        string id = NormalizeId(permitId);
        if (string.IsNullOrEmpty(id))
            return string.Empty;

        if (TryGetSkillBookForPermit(id, out SkillBookItemSO book))
            return LocalizeFormat("inventory.read_item_format", "Read {0}", book.GetDisplayName());

        return LocalizeFormat("inventory.read_permit_format", "Read permit {0}", id);
    }

    public bool TryAddItem(ItemDefinitionSO itemDefinition, int quantity = 1)
    {
        if (itemDefinition == null)
            return false;

        return TryAddItem(itemDefinition.itemId, quantity, null, null);
    }

    public bool TryAddItem(string itemId, int quantity = 1)
    {
        return TryAddItem(itemId, quantity, null, null);
    }

    public bool TryAddItem(ItemDefinitionSO itemDefinition, int quantity, PlayerEquipmentController equipmentController, string ignoreEquippedSlotId = null)
    {
        if (itemDefinition == null)
            return false;

        return TryAddItem(itemDefinition.itemId, quantity, equipmentController, ignoreEquippedSlotId);
    }

    public bool TryAddItem(string itemId, int quantity, PlayerEquipmentController equipmentController, string ignoreEquippedSlotId = null)
    {
        InitializeIfNeeded();

        string id = NormalizeId(itemId);
        if (string.IsNullOrEmpty(id) || quantity <= 0)
            return false;

        _definitionsById.TryGetValue(id, out ItemDefinitionSO definition);
        if (definition != null && definition.isUnique && ContainsOwnedItem(id, equipmentController, ignoreEquippedSlotId))
            return false;

        bool inheritedSeen = HasAnySeenStateForItem(id);
        bool inheritedRead = HasAnyReadStateForItem(id);
        int remaining = definition != null && definition.isUnique ? 1 : quantity;
        int maxStack = GetMaxStackSize(definition);
        bool changed = false;

        List<InventoryItemState> orderedStates = GetOrderedStatesForItem(id);
        if (maxStack == int.MaxValue && orderedStates.Count > 0)
        {
            orderedStates[0].quantity += remaining;
            remaining = 0;
            changed = true;
        }
        else if (maxStack > 1)
        {
            for (int i = 0; i < orderedStates.Count && remaining > 0; i++)
            {
                InventoryItemState state = orderedStates[i];
                int freeSpace = maxStack - Mathf.Max(0, state.quantity);
                if (freeSpace <= 0)
                    continue;

                int added = Mathf.Min(freeSpace, remaining);
                state.quantity += added;
                remaining -= added;
                changed = true;
            }
        }

        while (remaining > 0)
        {
            int stackQuantity = maxStack == int.MaxValue ? remaining : Mathf.Min(maxStack, remaining);
            items.Add(new InventoryItemState
            {
                stackId = GenerateStackId(),
                itemId = id,
                quantity = stackQuantity,
                displayOrder = GetNextDisplayOrder(),
                isSeen = inheritedSeen,
                isRead = inheritedRead
            });

            remaining -= stackQuantity;
            changed = true;
        }

        if (!changed)
            return false;

        ApplyState(notifyStateChanged: true, saveState: true);
        return true;
    }

    public bool TryUseItem(string itemId, out string reason)
    {
        InitializeIfNeeded();

        InventoryItemState state = FindFirstStateByItemId(itemId);
        if (state == null)
        {
            reason = Localize("inventory.not_in_inventory", "Item is not in the inventory.");
            return false;
        }

        return TryUseItemStack(state.stackId, out reason);
    }

    public bool TryUseItemStack(string stackId, out string reason)
    {
        InitializeIfNeeded();

        InventoryItemState state = FindStateByStackId(stackId);
        if (state == null || state.quantity <= 0)
        {
            reason = Localize("inventory.not_in_inventory", "Item is not in the inventory.");
            return false;
        }

        string itemId = NormalizeId(state.itemId);
        if (string.IsNullOrEmpty(itemId) || !_definitionsById.TryGetValue(itemId, out ItemDefinitionSO definition) || definition == null)
        {
            reason = LocalizeFormat(
                "inventory.missing_definition_format",
                "Item definition '{0}' could not be resolved.",
                itemId);
            return false;
        }

        if (!definition.CanUse(this, out reason))
            return false;

        bool used = definition.TryUse(this, out reason);
        if (!used)
            return false;

        if (definition.keepAfterUse)
            return true;

        if (!ConsumeStackInternal(state.stackId, 1))
            return true;

        ApplyState(notifyStateChanged: true, saveState: true);
        return true;
    }

    public bool TryPeekStackDefinition(string stackId, out ItemDefinitionSO definition, out string reason)
    {
        InitializeIfNeeded();

        InventoryItemState state = FindStateByStackId(stackId);
        if (state == null || state.quantity <= 0)
        {
            definition = null;
            reason = Localize("inventory.not_in_inventory", "Item is not in the inventory.");
            return false;
        }

        string itemId = NormalizeId(state.itemId);
        if (string.IsNullOrEmpty(itemId) || !_definitionsById.TryGetValue(itemId, out definition) || definition == null)
        {
            definition = null;
            reason = LocalizeFormat(
                "inventory.missing_definition_format",
                "Item definition '{0}' could not be resolved.",
                itemId);
            return false;
        }

        reason = string.Empty;
        return true;
    }

    public bool TryTakeOneFromStack(string stackId, out ItemDefinitionSO definition, out string reason)
    {
        InitializeIfNeeded();

        if (!TryPeekStackDefinition(stackId, out definition, out reason))
            return false;

        if (!ConsumeStackInternal(stackId, 1))
        {
            reason = Localize("inventory.failed_remove", "Failed to remove item from inventory.");
            return false;
        }

        ApplyState(notifyStateChanged: true, saveState: true);
        reason = string.Empty;
        return true;
    }

    public bool TryDiscardItem(string itemId, out string reason)
    {
        InitializeIfNeeded();

        InventoryItemState state = FindFirstStateByItemId(itemId);
        if (state == null)
        {
            reason = Localize("inventory.not_in_inventory", "Item is not in the inventory.");
            return false;
        }

        return TryDiscardItemStack(state.stackId, out reason);
    }

    public bool TryDiscardItemStack(string stackId, out string reason)
    {
        InitializeIfNeeded();

        InventoryItemState state = FindStateByStackId(stackId);
        if (state == null || state.quantity <= 0)
        {
            reason = Localize("inventory.not_in_inventory", "Item is not in the inventory.");
            return false;
        }

        string itemId = NormalizeId(state.itemId);
        if (string.IsNullOrEmpty(itemId) || !_definitionsById.TryGetValue(itemId, out ItemDefinitionSO definition) || definition == null)
        {
            reason = LocalizeFormat(
                "inventory.missing_definition_format",
                "Item definition '{0}' could not be resolved.",
                itemId);
            return false;
        }

        if (!definition.CanDiscard(this, out reason))
            return false;

        items.Remove(state);
        ApplyState(notifyStateChanged: true, saveState: true);
        reason = string.Empty;
        return true;
    }

    public bool TryReadSkillBook(SkillBookItemSO book, out string reason)
    {
        InitializeIfNeeded();

        if (book == null)
        {
            reason = Localize("inventory.skillbook_missing", "Skill book definition is missing.");
            return false;
        }

        string itemId = NormalizeId(book.itemId);
        if (string.IsNullOrEmpty(itemId) || !ContainsItem(itemId))
        {
            reason = Localize("inventory.skillbook_not_in_inventory", "Skill book is not in the inventory.");
            return false;
        }

        if (IsItemRead(itemId))
        {
            reason = Localize("inventory.skillbook_already_read", "Skill book has already been read.");
            return false;
        }

        bool changed = false;
        for (int i = 0; i < items.Count; i++)
        {
            InventoryItemState state = items[i];
            if (state == null || state.quantity <= 0 || state.isRead)
                continue;
            if (!string.Equals(NormalizeId(state.itemId), itemId, StringComparison.Ordinal))
                continue;

            state.isRead = true;
            changed = true;
        }

        if (changed)
        {
            ApplyState(notifyStateChanged: true, saveState: true);
            SkillBookRead?.Invoke(book);
        }

        reason = string.Empty;
        return true;
    }

    public bool CompactStacksByItemId()
    {
        InitializeIfNeeded();

        if (!CompactStacksByItemIdInternal())
            return false;

        ApplyState(notifyStateChanged: true, saveState: true);
        return true;
    }

    public bool SortStacksByItemId(bool compactStacks = true)
    {
        InitializeIfNeeded();

        bool changed = false;

        if (compactStacks)
            changed |= CompactStacksByItemIdInternal();

        if (items != null && items.Count > 0)
            items.Sort(CompareStateByItemIdThenDisplayOrder);

        changed |= ApplyDisplayOrdersFromCurrentOrder();

        if (!changed)
            return false;

        ApplyState(notifyStateChanged: true, saveState: true);
        return true;
    }

    public void ResetToEmptyState(bool saveAfterReset = true)
    {
        InitializeIfNeeded();

        items.Clear();
        ApplyState(notifyStateChanged: true, saveState: saveAfterReset);
    }

    public string ExportStateJson(bool prettyPrint = false)
    {
        InitializeIfNeeded();

        var data = new InventoryStateData
        {
            items = CloneStateList(items)
        };

        return JsonUtility.ToJson(data, prettyPrint);
    }

    public bool ImportStateJson(string json, bool notifyStateChanged = true, bool saveAfterImport = true)
    {
        InitializeIfNeeded();
        return TryImportStateJsonInternal(json, notifyStateChanged, saveAfterImport);
    }

    public bool SaveStateToSlot(int slotIndex)
    {
        InitializeIfNeeded();

        GameSaveService saveService = ResolveSaveService();
        if (saveService == null)
            return false;

        string json = ExportStateJson(false);
        string normalized = NormalizeStateJson(json);

        saveService.SaveInventoryStateForSlot(slotIndex, json);
        if (saveService.SelectedSlotIndex == slotIndex)
        {
            _lastSyncedSlotIndex = slotIndex;
            _lastSyncedStateJson = normalized;
        }

        return true;
    }

    public bool SaveStateToSelectedSlot()
    {
        InitializeIfNeeded();

        GameSaveService saveService = ResolveSaveService();
        if (saveService == null)
            return false;

        string json = ExportStateJson(false);
        _lastSyncedSlotIndex = saveService.SelectedSlotIndex;
        _lastSyncedStateJson = NormalizeStateJson(json);
        saveService.SaveInventoryState(json);
        return true;
    }

    public bool LoadStateFromSlot(int slotIndex, bool notifyStateChanged = true)
    {
        InitializeIfNeeded();

        GameSaveService saveService = ResolveSaveService();
        if (saveService == null)
            return false;

        if (!saveService.TryGetInventoryStateForSlot(slotIndex, out string json))
            return false;

        bool imported = TryImportStateJsonInternal(json, notifyStateChanged, saveAfterImport: false);
        if (imported)
        {
            _lastSyncedSlotIndex = slotIndex;
            _lastSyncedStateJson = NormalizeStateJson(json);
        }

        return imported;
    }

    public bool LoadStateFromSelectedSlot(bool notifyStateChanged = true)
    {
        InitializeIfNeeded();

        GameSaveService saveService = ResolveSaveService();
        if (saveService == null)
            return false;

        if (!saveService.TryGetInventoryState(out string json))
            return false;

        bool imported = TryImportStateJsonInternal(json, notifyStateChanged, saveAfterImport: false);
        if (imported)
        {
            _lastSyncedSlotIndex = saveService.SelectedSlotIndex;
            _lastSyncedStateJson = NormalizeStateJson(json);
        }

        return imported;
    }

    public static string NormalizeId(string id)
    {
        return string.IsNullOrWhiteSpace(id) ? string.Empty : id.Trim();
    }

    private void InitializeIfNeeded()
    {
        if (_initialized || _isInitializing)
            return;

        _isInitializing = true;
        try
        {
            RebuildDefinitionIndex();
            _initialized = true;

            bool loaded = false;
            if (autoLoadStateFromSelectedSlot)
            {
                GameSaveService saveService = ResolveSaveService();
                if (saveService != null && saveService.TryGetInventoryState(out string json))
                {
                    loaded = TryImportStateJsonInternal(json, notifyStateChanged: false, saveAfterImport: false);
                    if (loaded)
                    {
                        _lastSyncedSlotIndex = saveService.SelectedSlotIndex;
                        _lastSyncedStateJson = NormalizeStateJson(json);
                    }
                }
                else if (saveService != null)
                {
                    _lastSyncedSlotIndex = saveService.SelectedSlotIndex;
                    _lastSyncedStateJson = string.Empty;
                }
            }

            if (!loaded)
                ApplyState(notifyStateChanged: false, saveState: false);
        }
        finally
        {
            _isInitializing = false;
        }
    }

    private bool TryImportStateJsonInternal(string json, bool notifyStateChanged, bool saveAfterImport)
    {
        if (string.IsNullOrWhiteSpace(json))
            return false;

        InventoryStateData data;
        try
        {
            data = JsonUtility.FromJson<InventoryStateData>(json);
        }
        catch
        {
            return false;
        }

        if (data == null)
            return false;

        items.Clear();
        if (data.items != null)
            items.AddRange(CloneStateList(data.items));

        ApplyState(notifyStateChanged, saveAfterImport);
        return true;
    }

    private void RebuildDefinitionIndex()
    {
        _definitionsById.Clear();
        _skillBooksByPermitId.Clear();

        if (itemRegistry != null && itemRegistry.Items != null)
        {
            IReadOnlyList<ItemDefinitionSO> registryItems = itemRegistry.Items;
            for (int i = 0; i < registryItems.Count; i++)
                RegisterDefinition(registryItems[i], "itemRegistry");
        }

        if (registeredItems != null)
        {
            for (int i = 0; i < registeredItems.Length; i++)
                RegisterDefinition(registeredItems[i], "registeredItems");
        }

        if (_definitionsById.Count == 0)
            Debug.LogWarning("[InventoryService] No item definitions were registered. Assign an ItemRegistrySO or populate registeredItems.", this);
    }

    private void RegisterDefinition(ItemDefinitionSO definition, string source)
    {
        if (definition == null)
            return;

        string itemId = NormalizeId(definition.itemId);
        if (string.IsNullOrEmpty(itemId))
        {
            Debug.LogWarning($"[InventoryService] Skipped item definition without itemId from {source}.", definition);
            return;
        }

        if (_definitionsById.ContainsKey(itemId))
        {
            Debug.LogWarning($"[InventoryService] Duplicate item id '{itemId}' ignored.", definition);
            return;
        }

        _definitionsById[itemId] = definition;

        if (definition is not SkillBookItemSO book)
            return;

        string permitId = NormalizeId(book.grantPermitId);
        if (string.IsNullOrEmpty(permitId))
            return;

        if (_skillBooksByPermitId.ContainsKey(permitId))
        {
            Debug.LogWarning($"[InventoryService] Duplicate permit id '{permitId}' ignored.", book);
            return;
        }

        _skillBooksByPermitId[permitId] = book;
    }

    private void ApplyState(bool notifyStateChanged, bool saveState)
    {
        if (_isApplyingState)
            return;

        _isApplyingState = true;
        try
        {
            SanitizeStates();
            RebuildGrantedPermits();

            if (saveState && autoSaveStateToSelectedSlot)
            {
                string exported = ExportStateJson(false);
                string normalized = NormalizeStateJson(exported);
                GameSaveService saveService = ResolveSaveService();
                int selectedSlotIndex = saveService != null ? saveService.SelectedSlotIndex : -1;

                if (saveService != null &&
                    (selectedSlotIndex != _lastSyncedSlotIndex || !string.Equals(normalized, _lastSyncedStateJson, StringComparison.Ordinal)))
                {
                    _lastSyncedSlotIndex = selectedSlotIndex;
                    _lastSyncedStateJson = normalized;
                    saveService.SaveInventoryState(exported);
                }
            }

            if (notifyStateChanged)
                InventoryChanged?.Invoke();
        }
        finally
        {
            _isApplyingState = false;
        }
    }

    private bool SanitizeStates()
    {
        if (items == null)
        {
            items = new List<InventoryItemState>();
            _nextDisplayOrder = 0;
            return true;
        }

        List<InventoryItemState> original = CloneStateList(items);
        items.Sort(CompareStateByDisplayOrder);

        var sanitized = new List<InventoryItemState>(items.Count);
        var usedStackIds = new HashSet<string>(StringComparer.Ordinal);
        var seenUniqueItemIds = new HashSet<string>(StringComparer.Ordinal);

        for (int i = 0; i < items.Count; i++)
        {
            InventoryItemState state = items[i];
            if (state == null)
                continue;

            string itemId = NormalizeId(state.itemId);
            if (string.IsNullOrEmpty(itemId))
                continue;

            if (state.quantity <= 0)
                continue;

            string stackId = NormalizeId(state.stackId);
            if (string.IsNullOrEmpty(stackId) || !usedStackIds.Add(stackId))
                stackId = GenerateUniqueStackId(usedStackIds);

            state.stackId = stackId;
            state.itemId = itemId;

            _definitionsById.TryGetValue(itemId, out ItemDefinitionSO definition);
            if (definition != null && definition is not SkillBookItemSO)
                state.isRead = false;

            if (definition != null && definition.isUnique)
            {
                if (!seenUniqueItemIds.Add(itemId))
                    continue;

                state.quantity = 1;
                sanitized.Add(state);
                continue;
            }

            int maxStack = GetMaxStackSize(definition);
            if (maxStack < int.MaxValue && state.quantity > maxStack)
            {
                int remaining = state.quantity;
                bool isSeen = state.isSeen;
                bool isRead = state.isRead;
                int firstDisplayOrder = state.displayOrder;
                bool firstStack = true;

                while (remaining > 0)
                {
                    int stackQuantity = Mathf.Min(maxStack, remaining);
                    sanitized.Add(new InventoryItemState
                    {
                        stackId = GenerateUniqueStackId(usedStackIds),
                        itemId = itemId,
                        quantity = stackQuantity,
                        displayOrder = firstStack ? firstDisplayOrder : int.MaxValue,
                        isSeen = isSeen,
                        isRead = isRead
                    });

                    remaining -= stackQuantity;
                    firstStack = false;
                }

                continue;
            }

            sanitized.Add(state);
        }

        items.Clear();
        items.AddRange(sanitized);
        NormalizeDisplayOrders();
        return !AreStateListsEqual(original, items);
    }

    private bool RebuildGrantedPermits()
    {
        var rebuilt = new HashSet<string>(StringComparer.Ordinal);

        for (int i = 0; i < items.Count; i++)
        {
            InventoryItemState state = items[i];
            if (state == null || !state.isRead)
                continue;

            string itemId = NormalizeId(state.itemId);
            if (string.IsNullOrEmpty(itemId))
                continue;

            if (!_definitionsById.TryGetValue(itemId, out ItemDefinitionSO definition) || definition is not SkillBookItemSO book)
                continue;

            string permitId = NormalizeId(book.grantPermitId);
            if (!string.IsNullOrEmpty(permitId))
                rebuilt.Add(permitId);
        }

        if (rebuilt.SetEquals(_grantedPermitIds))
            return false;

        _grantedPermitIds.Clear();
        foreach (string permitId in rebuilt)
            _grantedPermitIds.Add(permitId);

        return true;
    }

    private static bool AreStateListsEqual(List<InventoryItemState> a, List<InventoryItemState> b)
    {
        int countA = a != null ? a.Count : 0;
        int countB = b != null ? b.Count : 0;
        if (countA != countB)
            return false;

        for (int i = 0; i < countA; i++)
        {
            InventoryItemState left = a[i];
            InventoryItemState right = b[i];

            if (left == null || right == null)
                return left == right;

            if (!string.Equals(NormalizeId(left.stackId), NormalizeId(right.stackId), StringComparison.Ordinal))
                return false;
            if (!string.Equals(NormalizeId(left.itemId), NormalizeId(right.itemId), StringComparison.Ordinal))
                return false;
            if (left.quantity != right.quantity)
                return false;
            if (left.displayOrder != right.displayOrder)
                return false;
            if (left.isSeen != right.isSeen)
                return false;
            if (left.isRead != right.isRead)
                return false;
        }

        return true;
    }

    private bool CompactStacksByItemIdInternal()
    {
        if (items == null || items.Count == 0)
            return false;

        items.Sort(CompareStateByDisplayOrder);

        var groupedStates = new Dictionary<string, List<InventoryItemState>>(StringComparer.Ordinal);
        for (int i = 0; i < items.Count; i++)
        {
            InventoryItemState state = items[i];
            if (state == null || state.quantity <= 0)
                continue;

            string itemId = NormalizeId(state.itemId);
            if (string.IsNullOrEmpty(itemId))
                continue;

            if (!groupedStates.TryGetValue(itemId, out List<InventoryItemState> group))
            {
                group = new List<InventoryItemState>();
                groupedStates[itemId] = group;
            }

            group.Add(state);
        }

        bool changed = false;
        var stackIdsToRemove = new HashSet<string>(StringComparer.Ordinal);

        foreach (KeyValuePair<string, List<InventoryItemState>> pair in groupedStates)
        {
            string itemId = pair.Key;
            List<InventoryItemState> group = pair.Value;
            if (group == null || group.Count <= 1)
                continue;

            _definitionsById.TryGetValue(itemId, out ItemDefinitionSO definition);
            if (definition != null && definition.isUnique)
                continue;

            int maxStack = GetMaxStackSize(definition);
            if (maxStack <= 1)
                continue;

            int totalQuantity = 0;
            int unseenCount = 0;
            bool anyRead = false;
            for (int i = 0; i < group.Count; i++)
            {
                totalQuantity += Mathf.Max(1, group[i].quantity);
                if (!group[i].isSeen)
                    unseenCount++;
                anyRead |= group[i].isRead;
            }

            List<int> desiredQuantities = BuildCompactQuantities(totalQuantity, maxStack);
            int desiredCount = desiredQuantities.Count;
            int unseenResultCount = Mathf.Min(unseenCount, desiredCount);

            for (int i = 0; i < desiredCount; i++)
            {
                InventoryItemState target = group[i];
                int desiredQuantity = desiredQuantities[i];
                bool desiredSeen = i >= unseenResultCount;

                if (target.quantity != desiredQuantity)
                {
                    target.quantity = desiredQuantity;
                    changed = true;
                }

                if (target.isSeen != desiredSeen)
                {
                    target.isSeen = desiredSeen;
                    changed = true;
                }

                if (target.isRead != anyRead)
                {
                    target.isRead = anyRead;
                    changed = true;
                }
            }

            for (int i = desiredCount; i < group.Count; i++)
            {
                stackIdsToRemove.Add(group[i].stackId);
                changed = true;
            }
        }

        if (!changed)
            return false;

        for (int i = items.Count - 1; i >= 0; i--)
        {
            InventoryItemState state = items[i];
            if (state == null)
                continue;
            if (stackIdsToRemove.Contains(state.stackId))
                items.RemoveAt(i);
        }

        return true;
    }

    private static List<InventoryItemState> CloneStateList(List<InventoryItemState> source)
    {
        var clone = new List<InventoryItemState>();
        if (source == null)
            return clone;

        for (int i = 0; i < source.Count; i++)
        {
            InventoryItemState item = source[i];
            if (item == null)
                continue;

            clone.Add(new InventoryItemState
            {
                stackId = NormalizeId(item.stackId),
                itemId = NormalizeId(item.itemId),
                quantity = Mathf.Max(1, item.quantity),
                displayOrder = item.displayOrder,
                isSeen = item.isSeen,
                isRead = item.isRead
            });
        }

        return clone;
    }

    private bool ConsumeStackInternal(string stackId, int quantity)
    {
        if (quantity <= 0)
            return false;

        InventoryItemState state = FindStateByStackId(stackId);
        if (state == null)
            return false;

        int next = state.quantity - quantity;
        if (next > 0)
        {
            state.quantity = next;
            return true;
        }

        items.Remove(state);
        return true;
    }

    private static int GetMaxStackSize(ItemDefinitionSO definition)
    {
        if (definition == null)
            return int.MaxValue;

        if (definition.isUnique)
            return 1;

        return Mathf.Max(1, definition.maxStackSize);
    }

    private int GetNextDisplayOrder()
    {
        int next = Mathf.Max(0, _nextDisplayOrder);
        _nextDisplayOrder = next + 1;
        return next;
    }

    private bool NormalizeDisplayOrders()
    {
        if (items == null || items.Count == 0)
        {
            bool reset = _nextDisplayOrder != 0;
            _nextDisplayOrder = 0;
            return reset;
        }

        items.Sort(CompareStateByDisplayOrder);

        bool changed = false;
        for (int i = 0; i < items.Count; i++)
        {
            InventoryItemState state = items[i];
            if (state == null)
                continue;

            if (state.displayOrder != i)
            {
                state.displayOrder = i;
                changed = true;
            }
        }

        if (_nextDisplayOrder != items.Count)
        {
            _nextDisplayOrder = items.Count;
            changed = true;
        }

        return changed;
    }

    private bool ApplyDisplayOrdersFromCurrentOrder()
    {
        if (items == null || items.Count == 0)
        {
            bool reset = _nextDisplayOrder != 0;
            _nextDisplayOrder = 0;
            return reset;
        }

        bool changed = false;
        for (int i = 0; i < items.Count; i++)
        {
            InventoryItemState state = items[i];
            if (state == null)
                continue;

            if (state.displayOrder != i)
            {
                state.displayOrder = i;
                changed = true;
            }
        }

        if (_nextDisplayOrder != items.Count)
        {
            _nextDisplayOrder = items.Count;
            changed = true;
        }

        return changed;
    }

    private static int CompareStateByDisplayOrder(InventoryItemState left, InventoryItemState right)
    {
        if (ReferenceEquals(left, right))
            return 0;
        if (left == null)
            return 1;
        if (right == null)
            return -1;

        int orderCompare = left.displayOrder.CompareTo(right.displayOrder);
        if (orderCompare != 0)
            return orderCompare;

        int itemCompare = string.CompareOrdinal(NormalizeId(left.itemId), NormalizeId(right.itemId));
        if (itemCompare != 0)
            return itemCompare;

        return string.CompareOrdinal(NormalizeId(left.stackId), NormalizeId(right.stackId));
    }

    private static int CompareStateByItemIdThenDisplayOrder(InventoryItemState left, InventoryItemState right)
    {
        if (ReferenceEquals(left, right))
            return 0;
        if (left == null)
            return 1;
        if (right == null)
            return -1;

        int itemCompare = string.CompareOrdinal(NormalizeId(left.itemId), NormalizeId(right.itemId));
        if (itemCompare != 0)
            return itemCompare;

        int orderCompare = left.displayOrder.CompareTo(right.displayOrder);
        if (orderCompare != 0)
            return orderCompare;

        return string.CompareOrdinal(NormalizeId(left.stackId), NormalizeId(right.stackId));
    }

    private InventoryItemState FindStateByStackId(string stackId)
    {
        string normalized = NormalizeId(stackId);
        if (string.IsNullOrEmpty(normalized))
            return null;

        for (int i = 0; i < items.Count; i++)
        {
            InventoryItemState state = items[i];
            if (state == null || state.quantity <= 0)
                continue;
            if (string.Equals(NormalizeId(state.stackId), normalized, StringComparison.Ordinal))
                return state;
        }

        return null;
    }

    private InventoryItemState FindFirstStateByItemId(string itemId)
    {
        string normalized = NormalizeId(itemId);
        if (string.IsNullOrEmpty(normalized))
            return null;

        InventoryItemState best = null;
        for (int i = 0; i < items.Count; i++)
        {
            InventoryItemState state = items[i];
            if (state == null || state.quantity <= 0)
                continue;
            if (!string.Equals(NormalizeId(state.itemId), normalized, StringComparison.Ordinal))
                continue;

            if (best == null || CompareStateByDisplayOrder(state, best) < 0)
                best = state;
        }

        return best;
    }

    private List<InventoryItemState> GetOrderedStatesForItem(string itemId)
    {
        string normalized = NormalizeId(itemId);
        var result = new List<InventoryItemState>();
        if (string.IsNullOrEmpty(normalized))
            return result;

        for (int i = 0; i < items.Count; i++)
        {
            InventoryItemState state = items[i];
            if (state == null || state.quantity <= 0)
                continue;
            if (string.Equals(NormalizeId(state.itemId), normalized, StringComparison.Ordinal))
                result.Add(state);
        }

        result.Sort(CompareStateByDisplayOrder);
        return result;
    }

    private bool HasAnySeenStateForItem(string itemId)
    {
        string normalized = NormalizeId(itemId);
        if (string.IsNullOrEmpty(normalized))
            return false;

        for (int i = 0; i < items.Count; i++)
        {
            InventoryItemState state = items[i];
            if (state == null || state.quantity <= 0)
                continue;
            if (state.isSeen && string.Equals(NormalizeId(state.itemId), normalized, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private bool HasAnyReadStateForItem(string itemId)
    {
        string normalized = NormalizeId(itemId);
        if (string.IsNullOrEmpty(normalized))
            return false;

        for (int i = 0; i < items.Count; i++)
        {
            InventoryItemState state = items[i];
            if (state == null || state.quantity <= 0)
                continue;
            if (state.isRead && string.Equals(NormalizeId(state.itemId), normalized, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static List<int> BuildCompactQuantities(int totalQuantity, int maxStack)
    {
        var result = new List<int>();
        int remaining = Mathf.Max(0, totalQuantity);
        if (remaining <= 0)
            return result;

        if (maxStack == int.MaxValue)
        {
            result.Add(remaining);
            return result;
        }

        int resolvedMaxStack = Mathf.Max(1, maxStack);
        while (remaining > 0)
        {
            int quantity = Mathf.Min(resolvedMaxStack, remaining);
            result.Add(quantity);
            remaining -= quantity;
        }

        return result;
    }

    private static string GenerateStackId()
    {
        return Guid.NewGuid().ToString("N");
    }

    private static string GenerateUniqueStackId(HashSet<string> usedStackIds)
    {
        string stackId;
        do
        {
            stackId = GenerateStackId();
        }
        while (!usedStackIds.Add(stackId));

        return stackId;
    }

    private void BindSaveService(GameSaveService saveService)
    {
        if (_boundSaveService == saveService)
            return;

        if (_boundSaveService != null)
            _boundSaveService.SaveChanged -= OnSaveChanged;

        _boundSaveService = saveService;

        if (_boundSaveService != null)
            _boundSaveService.SaveChanged += OnSaveChanged;
    }

    private void OnSaveChanged()
    {
        if (!_initialized)
            return;

        SyncWithSelectedSlot();
    }

    private void SyncWithSelectedSlot()
    {
        GameSaveService saveService = ResolveSaveService();
        if (saveService == null)
            return;

        int selectedSlotIndex = saveService.SelectedSlotIndex;
        bool hasState = saveService.TryGetInventoryState(out string json);
        string normalized = NormalizeStateJson(json);

        if (selectedSlotIndex == _lastSyncedSlotIndex &&
            string.Equals(normalized, _lastSyncedStateJson, StringComparison.Ordinal))
        {
            return;
        }

        if (!hasState || string.IsNullOrWhiteSpace(normalized))
        {
            items.Clear();
            _lastSyncedSlotIndex = selectedSlotIndex;
            _lastSyncedStateJson = string.Empty;
            ApplyState(notifyStateChanged: true, saveState: false);
            return;
        }

        if (TryImportStateJsonInternal(normalized, notifyStateChanged: true, saveAfterImport: false))
        {
            _lastSyncedSlotIndex = selectedSlotIndex;
            _lastSyncedStateJson = normalized;
        }
    }

    private GameSaveService ResolveSaveService()
    {
        return GameSaveService.Instance;
    }

    private static string NormalizeStateJson(string json)
    {
        return string.IsNullOrWhiteSpace(json) ? string.Empty : json.Trim();
    }

    private static string Localize(string key, string fallback)
    {
        if (!Application.isPlaying)
            return fallback;

        return GameLocalizationService.Instance.Get(key, fallback);
    }

    private static string LocalizeFormat(string key, string fallback, params object[] args)
    {
        if (!Application.isPlaying)
            return string.Format(fallback, args ?? Array.Empty<object>());

        return GameLocalizationService.Instance.Format(key, fallback, args);
    }
}
