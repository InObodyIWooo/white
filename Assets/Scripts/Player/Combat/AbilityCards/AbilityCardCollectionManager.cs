using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class AbilityCardCollectionManager : MonoBehaviour
{
    [SerializeField] private AbilityCardCatalogSO catalog;
    [SerializeField] private CombatSkillTreeManager skillTreeManager;
    [SerializeField] private bool autoResolveSkillTreeManager = true;

    [Header("Runtime State")]
    [SerializeField] private AbilityCardCollectionStateData state = new();

    [Header("Save")]
    [SerializeField] private bool autoLoadStateFromSelectedSlot = true;
    [SerializeField] private bool autoSaveStateToSelectedSlot = true;

    public event Action CollectionChanged;

    public AbilityCardCatalogSO Catalog => catalog;
    public IReadOnlyList<AbilityCardDefinitionSO> AllCards => _allCards;
    public IReadOnlyList<string> DiscoveredCardIds => state != null ? state.discoveredCardIds : Array.Empty<string>();

    private readonly Dictionary<string, AbilityCardDefinitionSO> _cardsById = new(StringComparer.Ordinal);
    private readonly List<AbilityCardDefinitionSO> _allCards = new();
    private readonly HashSet<string> _discoveredCardIds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> _discoveredAffixIdsByCard = new(StringComparer.Ordinal);
    private CombatSkillTreeManager _boundSkillTreeManager;
    private bool _initialized;
    private bool _isInitializing;
    private int _lastSyncedSlotIndex = -1;
    private string _lastSyncedStateJson = string.Empty;

    private void Awake()
    {
        InitializeIfNeeded();
    }

    private void OnEnable()
    {
        InitializeIfNeeded();
        if (autoResolveSkillTreeManager && skillTreeManager == null)
            skillTreeManager = ResolveSkillTreeManager();

        BindSkillTreeManager(skillTreeManager);
        DiscoverUnlockedCards();
    }

    private void OnDisable()
    {
        BindSkillTreeManager(null);
    }

    public void SetCatalog(AbilityCardCatalogSO value)
    {
        if (catalog == value)
            return;

        catalog = value;
        RebuildDefinitions(notify: true);
    }

    public void SetSkillTreeManager(CombatSkillTreeManager value)
    {
        if (skillTreeManager == value)
            return;

        skillTreeManager = value;
        BindSkillTreeManager(skillTreeManager);
        bool changed = DiscoverUnlockedCards();
        if (changed)
            PersistStateIfNeeded();
        CollectionChanged?.Invoke();
    }

    public void RebuildDefinitions(bool notify = true)
    {
        InitializeIfNeeded();
        _cardsById.Clear();
        _allCards.Clear();

        AbilityCardDefinitionSO[] cards = catalog != null ? catalog.cards : null;
        if (cards != null)
        {
            for (int i = 0; i < cards.Length; i++)
            {
                AbilityCardDefinitionSO card = cards[i];
                if (card == null)
                    continue;

                string cardId = card.CardId;
                if (string.IsNullOrEmpty(cardId) || _cardsById.ContainsKey(cardId))
                    continue;

                _cardsById.Add(cardId, card);
                _allCards.Add(card);
            }
        }

        DiscoverUnlockedCards();
        PersistStateIfNeeded();
        if (notify)
            CollectionChanged?.Invoke();
    }

    public bool TryGetCardById(string cardId, out AbilityCardDefinitionSO card)
    {
        InitializeIfNeeded();
        string normalized = AbilityCardIdUtility.NormalizeId(cardId);
        if (string.IsNullOrEmpty(normalized))
        {
            card = null;
            return false;
        }

        return _cardsById.TryGetValue(normalized, out card);
    }

    public bool IsNodeUnlocked(CombatSkillTreeNodeSO node)
    {
        if (node == null)
            return false;

        CombatSkillTreeManager tree = ResolveBoundSkillTreeManager();
        if (tree == null)
            return node.defaultUnlocked;

        return tree.IsNodeUnlocked(node);
    }

    public bool IsCardUnlocked(AbilityCardDefinitionSO card)
    {
        InitializeIfNeeded();
        if (card == null)
            return false;

        CombatSkillTreeNodeSO[] nodes = card.linkedNodes;
        if (nodes == null || nodes.Length == 0)
            return true;

        return TryGetUnlockRequirementNode(nodes, out CombatSkillTreeNodeSO unlockNode)
            ? IsNodeUnlocked(unlockNode)
            : true;
    }

    public bool IsCardDiscovered(AbilityCardDefinitionSO card)
    {
        InitializeIfNeeded();
        if (card == null)
            return false;

        string cardId = card.CardId;
        if (string.IsNullOrEmpty(cardId))
            return false;

        return IsCardUnlocked(card) || _discoveredCardIds.Contains(cardId);
    }

    public AbilityCardCollectionState GetCardState(AbilityCardDefinitionSO card)
    {
        if (card == null)
            return AbilityCardCollectionState.Locked;
        if (IsCardUnlocked(card))
            return AbilityCardCollectionState.Unlocked;
        if (IsCardDiscovered(card))
            return AbilityCardCollectionState.Discovered;
        return AbilityCardCollectionState.Locked;
    }

    public bool MarkDiscovered(AbilityCardDefinitionSO card, bool notify = true)
    {
        InitializeIfNeeded();
        if (card == null)
            return false;

        string cardId = card.CardId;
        if (string.IsNullOrEmpty(cardId) || !_discoveredCardIds.Add(cardId))
            return false;

        SyncSerializedStateFromSet();
        PersistStateIfNeeded();
        if (notify)
            CollectionChanged?.Invoke();
        return true;
    }

    public bool IsAffixDiscovered(AbilityCardDefinitionSO card, CombatEntrySO entry)
    {
        return IsAffixDiscovered(card, ResolveAffixId(entry));
    }

    public bool IsAffixDiscovered(AbilityCardDefinitionSO card, string affixId)
    {
        InitializeIfNeeded();
        if (card == null)
            return false;

        string normalizedCardId = card.CardId;
        string normalizedAffixId = AbilityCardIdUtility.NormalizeId(affixId);
        if (string.IsNullOrEmpty(normalizedCardId) || string.IsNullOrEmpty(normalizedAffixId))
            return false;

        return _discoveredAffixIdsByCard.TryGetValue(normalizedCardId, out HashSet<string> discoveredAffixes) &&
               discoveredAffixes.Contains(normalizedAffixId);
    }

    public bool MarkAffixDiscovered(AbilityCardDefinitionSO card, CombatEntrySO entry, bool notify = true)
    {
        return MarkAffixDiscovered(card, ResolveAffixId(entry), notify);
    }

    public bool MarkAffixDiscovered(AbilityCardDefinitionSO card, string affixId, bool notify = true)
    {
        InitializeIfNeeded();
        if (card == null)
            return false;

        string normalizedCardId = card.CardId;
        string normalizedAffixId = AbilityCardIdUtility.NormalizeId(affixId);
        if (string.IsNullOrEmpty(normalizedCardId) || string.IsNullOrEmpty(normalizedAffixId))
            return false;

        if (!_discoveredAffixIdsByCard.TryGetValue(normalizedCardId, out HashSet<string> discoveredAffixes))
        {
            discoveredAffixes = new HashSet<string>(StringComparer.Ordinal);
            _discoveredAffixIdsByCard.Add(normalizedCardId, discoveredAffixes);
        }

        if (!discoveredAffixes.Add(normalizedAffixId))
            return false;

        SyncSerializedStateFromSet();
        PersistStateIfNeeded();
        if (notify)
            CollectionChanged?.Invoke();
        return true;
    }

    public AbilityCardAffixDiscoveryStateData GetAffixDiscoveryState(AbilityCardDefinitionSO card)
    {
        InitializeIfNeeded();
        if (card == null)
            return null;

        string normalizedCardId = card.CardId;
        if (string.IsNullOrEmpty(normalizedCardId))
            return null;

        var stateData = new AbilityCardAffixDiscoveryStateData
        {
            cardId = normalizedCardId
        };

        if (_discoveredAffixIdsByCard.TryGetValue(normalizedCardId, out HashSet<string> discoveredAffixes))
        {
            foreach (string affixId in discoveredAffixes)
                stateData.discoveredAffixIds.Add(affixId);

            stateData.discoveredAffixIds.Sort(StringComparer.Ordinal);
        }

        return stateData;
    }

    public bool TryResolveHighestUnlockedNode(AbilityCardDefinitionSO card, out CombatSkillTreeNodeSO node, out int nodeIndex)
    {
        node = null;
        nodeIndex = -1;

        if (card == null || card.linkedNodes == null)
            return false;

        for (int i = card.linkedNodes.Length - 1; i >= 0; i--)
        {
            CombatSkillTreeNodeSO candidate = card.linkedNodes[i];
            if (candidate == null || !IsNodeUnlocked(candidate))
                continue;

            node = candidate;
            nodeIndex = i;
            return true;
        }

        return false;
    }

    public void GetCardsLinkedToNode(CombatSkillTreeNodeSO node, List<AbilityCardDefinitionSO> results)
    {
        if (results == null)
            return;

        results.Clear();
        if (node == null)
            return;

        InitializeIfNeeded();
        for (int i = 0; i < _allCards.Count; i++)
        {
            AbilityCardDefinitionSO card = _allCards[i];
            if (card == null || card.linkedNodes == null)
                continue;

            for (int nodeIndex = 0; nodeIndex < card.linkedNodes.Length; nodeIndex++)
            {
                if (card.linkedNodes[nodeIndex] != node)
                    continue;

                results.Add(card);
                break;
            }
        }
    }

    public string ExportCollectionStateJson(bool prettyPrint = false)
    {
        InitializeIfNeeded();
        SyncSerializedStateFromSet();
        return JsonUtility.ToJson(state, prettyPrint);
    }

    public bool ImportCollectionStateJson(string json, bool notifyStateChanged = true)
    {
        return TryImportCollectionStateJsonInternal(json, notifyStateChanged, saveAfterImport: true);
    }

    private bool TryImportCollectionStateJsonInternal(string json, bool notifyStateChanged, bool saveAfterImport)
    {
        InitializeIfNeeded();
        if (string.IsNullOrWhiteSpace(json))
            return false;

        AbilityCardCollectionStateData imported;
        try
        {
            imported = JsonUtility.FromJson<AbilityCardCollectionStateData>(json);
        }
        catch
        {
            return false;
        }

        if (imported == null)
            return false;

        state = imported;
        SyncSetFromSerializedState();
        DiscoverUnlockedCards();
        if (saveAfterImport)
            PersistStateIfNeeded();
        if (notifyStateChanged)
            CollectionChanged?.Invoke();
        return true;
    }

    private void InitializeIfNeeded()
    {
        if (_initialized || _isInitializing)
            return;

        _isInitializing = true;
        try
        {
            if (state == null)
                state = new AbilityCardCollectionStateData();

            SyncSetFromSerializedState();
            _initialized = true;
            RebuildDefinitions(notify: false);

            bool loaded = false;
            if (autoLoadStateFromSelectedSlot)
            {
                GameSaveService saveService = GameSaveService.Instance;
                if (saveService != null && saveService.TryGetAbilityCardCollectionState(out string json))
                {
                    loaded = TryImportCollectionStateJsonInternal(json, notifyStateChanged: false, saveAfterImport: false);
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
            {
                DiscoverUnlockedCards();
                PersistStateIfNeeded();
            }
        }
        finally
        {
            _isInitializing = false;
        }
    }

    private bool DiscoverUnlockedCards()
    {
        bool changed = false;
        for (int i = 0; i < _allCards.Count; i++)
        {
            AbilityCardDefinitionSO card = _allCards[i];
            if (card == null || !IsCardUnlocked(card))
                continue;

            string cardId = card.CardId;
            if (string.IsNullOrEmpty(cardId))
                continue;

            if (_discoveredCardIds.Add(cardId))
                changed = true;
        }

        if (!changed)
            return false;

        SyncSerializedStateFromSet();
        return true;
    }

    private void SyncSetFromSerializedState()
    {
        _discoveredCardIds.Clear();
        _discoveredAffixIdsByCard.Clear();
        if (state == null)
            state = new AbilityCardCollectionStateData();

        if (state.discoveredCardIds == null)
            state.discoveredCardIds = new List<string>();
        if (state.discoveredAffixes == null)
            state.discoveredAffixes = new List<AbilityCardAffixDiscoveryStateData>();

        for (int i = 0; i < state.discoveredCardIds.Count; i++)
        {
            string normalized = AbilityCardIdUtility.NormalizeId(state.discoveredCardIds[i]);
            if (!string.IsNullOrEmpty(normalized))
                _discoveredCardIds.Add(normalized);
        }

        for (int i = 0; i < state.discoveredAffixes.Count; i++)
        {
            AbilityCardAffixDiscoveryStateData affixState = state.discoveredAffixes[i];
            if (affixState == null)
                continue;

            string normalizedCardId = AbilityCardIdUtility.NormalizeId(affixState.cardId);
            if (string.IsNullOrEmpty(normalizedCardId))
                continue;

            if (!_discoveredAffixIdsByCard.TryGetValue(normalizedCardId, out HashSet<string> affixIds))
            {
                affixIds = new HashSet<string>(StringComparer.Ordinal);
                _discoveredAffixIdsByCard.Add(normalizedCardId, affixIds);
            }

            List<string> discoveredAffixIds = affixState.discoveredAffixIds;
            if (discoveredAffixIds == null)
                continue;

            for (int affixIndex = 0; affixIndex < discoveredAffixIds.Count; affixIndex++)
            {
                string normalizedAffixId = AbilityCardIdUtility.NormalizeId(discoveredAffixIds[affixIndex]);
                if (!string.IsNullOrEmpty(normalizedAffixId))
                    affixIds.Add(normalizedAffixId);
            }
        }
    }

    private void SyncSerializedStateFromSet()
    {
        if (state == null)
            state = new AbilityCardCollectionStateData();

        if (state.discoveredCardIds == null)
            state.discoveredCardIds = new List<string>();
        if (state.discoveredAffixes == null)
            state.discoveredAffixes = new List<AbilityCardAffixDiscoveryStateData>();

        state.discoveredCardIds.Clear();
        foreach (string id in _discoveredCardIds)
            state.discoveredCardIds.Add(id);

        state.discoveredCardIds.Sort(StringComparer.Ordinal);

        state.discoveredAffixes.Clear();
        foreach (KeyValuePair<string, HashSet<string>> pair in _discoveredAffixIdsByCard)
        {
            string cardId = pair.Key;
            HashSet<string> affixIds = pair.Value;
            if (string.IsNullOrEmpty(cardId) || affixIds == null || affixIds.Count == 0)
                continue;

            var affixState = new AbilityCardAffixDiscoveryStateData
            {
                cardId = cardId
            };

            foreach (string affixId in affixIds)
                affixState.discoveredAffixIds.Add(affixId);

            affixState.discoveredAffixIds.Sort(StringComparer.Ordinal);
            state.discoveredAffixes.Add(affixState);
        }

        state.discoveredAffixes.Sort(static (left, right) => string.Compare(
            AbilityCardIdUtility.NormalizeId(left != null ? left.cardId : null),
            AbilityCardIdUtility.NormalizeId(right != null ? right.cardId : null),
            StringComparison.Ordinal));
    }

    private static string ResolveAffixId(CombatEntrySO entry)
    {
        if (entry == null)
            return string.Empty;

        string normalized = AbilityCardIdUtility.NormalizeId(entry.entryId);
        if (!string.IsNullOrEmpty(normalized))
            return normalized;

        return AbilityCardIdUtility.NormalizeId(entry.name);
    }

    private static bool TryGetUnlockRequirementNode(CombatSkillTreeNodeSO[] nodes, out CombatSkillTreeNodeSO node)
    {
        node = null;
        if (nodes == null || nodes.Length == 0)
            return false;

        for (int i = nodes.Length - 1; i >= 0; i--)
        {
            if (nodes[i] == null)
                continue;

            node = nodes[i];
            return true;
        }

        return false;
    }

    private CombatSkillTreeManager ResolveBoundSkillTreeManager()
    {
        if (skillTreeManager != null)
            return skillTreeManager;
        if (_boundSkillTreeManager != null)
            return _boundSkillTreeManager;
        if (!autoResolveSkillTreeManager)
            return null;

        skillTreeManager = ResolveSkillTreeManager();
        BindSkillTreeManager(skillTreeManager);
        return skillTreeManager;
    }

    private CombatSkillTreeManager ResolveSkillTreeManager()
    {
        CombatSkillTreeManager resolved = GetComponentInParent<CombatSkillTreeManager>();
        if (resolved != null)
            return resolved;
        return FindObjectOfType<CombatSkillTreeManager>(true);
    }

    private void BindSkillTreeManager(CombatSkillTreeManager tree)
    {
        if (_boundSkillTreeManager == tree)
            return;

        if (_boundSkillTreeManager != null)
            _boundSkillTreeManager.TreeStateChanged -= OnTreeStateChanged;

        _boundSkillTreeManager = tree;
        if (_boundSkillTreeManager != null)
            _boundSkillTreeManager.TreeStateChanged += OnTreeStateChanged;
    }

    private void OnTreeStateChanged()
    {
        if (DiscoverUnlockedCards())
            PersistStateIfNeeded();
        CollectionChanged?.Invoke();
    }

    private void PersistStateIfNeeded()
    {
        if (!autoSaveStateToSelectedSlot)
            return;

        GameSaveService saveService = GameSaveService.Instance;
        if (saveService == null)
            return;

        string exported = ExportCollectionStateJson(false);
        string normalized = NormalizeStateJson(exported);
        int selectedSlotIndex = saveService.SelectedSlotIndex;
        if (selectedSlotIndex == _lastSyncedSlotIndex &&
            string.Equals(normalized, _lastSyncedStateJson, StringComparison.Ordinal))
        {
            return;
        }

        _lastSyncedSlotIndex = selectedSlotIndex;
        _lastSyncedStateJson = normalized;
        saveService.SaveAbilityCardCollectionState(exported);
    }

    private static string NormalizeStateJson(string json)
    {
        return string.IsNullOrWhiteSpace(json) ? string.Empty : json.Trim();
    }
}
