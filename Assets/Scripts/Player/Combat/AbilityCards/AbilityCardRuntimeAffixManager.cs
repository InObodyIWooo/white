using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class AbilityCardRuntimeAffixState
{
    public string cardId = string.Empty;
    public List<string> equippedAffixIds = new();
}

[Serializable]
public sealed class AbilityCardRuntimeAffixSlotState
{
    public string cardId = string.Empty;
    public int flatBonusSlots = 0;
    public float percentBonusSlots = 0f;
}

[DisallowMultipleComponent]
public sealed class AbilityCardRuntimeAffixManager : MonoBehaviour
{
    private const string RuntimeAffixEntrySourceId = "ability_card_runtime_affixes";

    [SerializeField] private AbilityCardCollectionManager collectionManager;
    [SerializeField] private AbilityCardLoadoutManager loadoutManager;
    [SerializeField] private CombatEntryController combatEntryController;
    [SerializeField] private bool autoResolveReferences = true;

    [Header("Runtime State")]
    [SerializeField] private List<AbilityCardRuntimeAffixState> runtimeAffixes = new();
    [SerializeField] private List<AbilityCardRuntimeAffixSlotState> runtimeAffixSlots = new();

    public event Action AffixesChanged;

    private readonly Dictionary<string, AbilityCardRuntimeAffixState> _stateByCardId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AbilityCardRuntimeAffixSlotState> _slotStateByCardId = new(StringComparer.Ordinal);
    private readonly List<AbilityCardDefinitionSO> _equippedCards = new();
    private readonly List<AbilityCardAffixRecord> _recordBuffer = new();
    private readonly List<CombatBoundEntry> _appliedBoundEntries = new();
    private readonly List<CombatBoundEntry> _boundEntryBuffer = new();
    private readonly List<string> _equippedAffixIdBuffer = new();
    private AbilityCardCollectionManager _boundCollectionManager;
    private AbilityCardLoadoutManager _boundLoadoutManager;

    private void Awake()
    {
        ResolveReferences();
        RebuildRuntimeStateLookup();
    }

    private void OnEnable()
    {
        ResolveReferences();
        RebuildRuntimeStateLookup();
        BindManagers();
        SanitizeRuntimeAffixes(notify: false);
        ApplyRuntimeEntries();
    }

    private void OnDisable()
    {
        BindCollectionManager(null);
        BindLoadoutManager(null);
        ClearRuntimeEntries();
    }

    public void GetEquippedAffixIds(AbilityCardDefinitionSO card, List<string> results)
    {
        if (results == null)
            return;

        results.Clear();
        if (card == null)
            return;

        string cardId = card.CardId;
        if (string.IsNullOrEmpty(cardId) || !_stateByCardId.TryGetValue(cardId, out AbilityCardRuntimeAffixState state) || state == null)
            return;

        List<string> equippedIds = state.equippedAffixIds;
        if (equippedIds == null)
            return;

        for (int i = 0; i < equippedIds.Count; i++)
        {
            string affixId = AbilityCardIdUtility.NormalizeId(equippedIds[i]);
            if (!string.IsNullOrEmpty(affixId))
                results.Add(affixId);
        }
    }

    public bool IsAffixEquipped(AbilityCardDefinitionSO card, CombatEntrySO affixEntry)
    {
        return IsAffixEquipped(card, ResolveAffixId(affixEntry));
    }

    public bool IsAffixEquipped(AbilityCardDefinitionSO card, string affixId)
    {
        string normalizedCardId = card != null ? card.CardId : string.Empty;
        string normalizedAffixId = AbilityCardIdUtility.NormalizeId(affixId);
        if (string.IsNullOrEmpty(normalizedCardId) || string.IsNullOrEmpty(normalizedAffixId))
            return false;

        return _stateByCardId.TryGetValue(normalizedCardId, out AbilityCardRuntimeAffixState state) &&
               state != null &&
               state.equippedAffixIds != null &&
               state.equippedAffixIds.Contains(normalizedAffixId);
    }

    public int GetBaseAffixSlotCount(AbilityCardDefinitionSO card)
    {
        return card != null ? Mathf.Max(0, card.affixSlotCount) : 0;
    }

    public int GetMaxAffixSlotCount(AbilityCardDefinitionSO card)
    {
        int baseCount = GetBaseAffixSlotCount(card);
        if (card == null)
            return baseCount;

        string cardId = card.CardId;
        if (string.IsNullOrEmpty(cardId) || !_slotStateByCardId.TryGetValue(cardId, out AbilityCardRuntimeAffixSlotState slotState) || slotState == null)
            return baseCount;

        float scaled = baseCount * (1f + Mathf.Max(-1f, slotState.percentBonusSlots));
        int resolved = Mathf.CeilToInt(scaled) + Mathf.Max(0, slotState.flatBonusSlots);
        return Mathf.Max(0, resolved);
    }

    public bool SetRuntimeAffixSlotModifier(AbilityCardDefinitionSO card, int flatBonusSlots, float percentBonusSlots, bool notify = true)
    {
        if (card == null)
            return false;

        string cardId = card.CardId;
        if (string.IsNullOrEmpty(cardId))
            return false;

        flatBonusSlots = Mathf.Max(0, flatBonusSlots);
        percentBonusSlots = Mathf.Max(-1f, percentBonusSlots);

        bool isDefault = flatBonusSlots == 0 && Mathf.Approximately(percentBonusSlots, 0f);
        if (isDefault)
        {
            if (!_slotStateByCardId.Remove(cardId))
                return false;

            for (int i = runtimeAffixSlots.Count - 1; i >= 0; i--)
            {
                AbilityCardRuntimeAffixSlotState slotState = runtimeAffixSlots[i];
                if (slotState != null && string.Equals(AbilityCardIdUtility.NormalizeId(slotState.cardId), cardId, StringComparison.Ordinal))
                    runtimeAffixSlots.RemoveAt(i);
            }

            ApplyAndNotifyInternal(notify);
            return true;
        }

        AbilityCardRuntimeAffixSlotState state = GetOrCreateSlotState(cardId);
        if (state.flatBonusSlots == flatBonusSlots && Mathf.Approximately(state.percentBonusSlots, percentBonusSlots))
            return false;

        state.flatBonusSlots = flatBonusSlots;
        state.percentBonusSlots = percentBonusSlots;
        ApplyAndNotifyInternal(notify);
        return true;
    }

    public bool ClearRuntimeAffixSlotModifier(AbilityCardDefinitionSO card, bool notify = true)
    {
        return SetRuntimeAffixSlotModifier(card, 0, 0f, notify);
    }

    public bool CanCardAcceptAffix(AbilityCardDefinitionSO card, CombatEntrySO affixEntry)
    {
        if (card == null || affixEntry == null)
            return false;

        ResolveReferences();
        if (collectionManager != null && !collectionManager.IsCardUnlocked(card))
            return false;

        string targetAffixId = ResolveAffixId(affixEntry);
        if (string.IsNullOrEmpty(targetAffixId))
            return false;

        AbilityCardEntryCollector.CollectRecords(card, collectionManager, _recordBuffer);
        for (int i = 0; i < _recordBuffer.Count; i++)
        {
            AbilityCardAffixRecord record = _recordBuffer[i];
            if (record == null || !string.Equals(record.AffixId, targetAffixId, StringComparison.Ordinal))
                continue;

            return record.isAvailable;
        }

        return false;
    }

    public bool TryApplyAffix(AbilityCardDefinitionSO card, CombatEntrySO incomingAffix, string replacedAffixId = null)
    {
        if (!CanCardAcceptAffix(card, incomingAffix))
            return false;

        string cardId = card.CardId;
        string incomingAffixId = ResolveAffixId(incomingAffix);
        if (string.IsNullOrEmpty(cardId) || string.IsNullOrEmpty(incomingAffixId))
            return false;

        AbilityCardRuntimeAffixState state = GetOrCreateState(cardId);
        List<string> equippedAffixIds = state.equippedAffixIds;
        string normalizedReplacedAffixId = AbilityCardIdUtility.NormalizeId(replacedAffixId);

        if (!string.IsNullOrEmpty(normalizedReplacedAffixId))
        {
            for (int i = 0; i < equippedAffixIds.Count; i++)
            {
                if (!string.Equals(AbilityCardIdUtility.NormalizeId(equippedAffixIds[i]), normalizedReplacedAffixId, StringComparison.Ordinal))
                    continue;

                equippedAffixIds[i] = incomingAffixId;
                ApplyAndNotify();
                return true;
            }
        }

        for (int i = 0; i < equippedAffixIds.Count; i++)
        {
            if (string.Equals(AbilityCardIdUtility.NormalizeId(equippedAffixIds[i]), incomingAffixId, StringComparison.Ordinal))
                return false;
        }

        if (GetEquippedAffixCount(card, equippedAffixIds, includeBase: true) >= GetMaxAffixSlotCount(card))
            return false;

        equippedAffixIds.Add(incomingAffixId);
        ApplyAndNotify();
        return true;
    }

    public bool ClearAffixesForCard(AbilityCardDefinitionSO card)
    {
        string cardId = card != null ? card.CardId : string.Empty;
        if (string.IsNullOrEmpty(cardId) || !_stateByCardId.TryGetValue(cardId, out AbilityCardRuntimeAffixState state) || state == null)
            return false;

        if (state.equippedAffixIds == null || state.equippedAffixIds.Count == 0)
            return false;

        state.equippedAffixIds.Clear();
        ApplyAndNotify();
        return true;
    }

    private void ApplyAndNotify()
    {
        ApplyAndNotifyInternal(notify: true);
    }

    private void ApplyAndNotifyInternal(bool notify)
    {
        SanitizeRuntimeAffixes(notify: false);
        ApplyRuntimeEntries();
        if (notify)
            AffixesChanged?.Invoke();
    }

    private void ResolveReferences()
    {
        if (!autoResolveReferences)
            return;

        if (collectionManager == null)
            collectionManager = GetComponentInParent<AbilityCardCollectionManager>();
        if (collectionManager == null)
            collectionManager = FindObjectOfType<AbilityCardCollectionManager>(true);

        if (loadoutManager == null)
            loadoutManager = GetComponentInParent<AbilityCardLoadoutManager>();
        if (loadoutManager == null)
            loadoutManager = FindObjectOfType<AbilityCardLoadoutManager>(true);

        if (combatEntryController == null)
            combatEntryController = GetComponentInParent<CombatEntryController>();
        if (combatEntryController == null)
            combatEntryController = FindObjectOfType<CombatEntryController>(true);
    }

    private void BindManagers()
    {
        BindCollectionManager(collectionManager);
        BindLoadoutManager(loadoutManager);
    }

    private void BindCollectionManager(AbilityCardCollectionManager manager)
    {
        if (_boundCollectionManager == manager)
            return;

        if (_boundCollectionManager != null)
            _boundCollectionManager.CollectionChanged -= OnDependenciesChanged;

        _boundCollectionManager = manager;
        if (_boundCollectionManager != null)
            _boundCollectionManager.CollectionChanged += OnDependenciesChanged;
    }

    private void BindLoadoutManager(AbilityCardLoadoutManager manager)
    {
        if (_boundLoadoutManager == manager)
            return;

        if (_boundLoadoutManager != null)
            _boundLoadoutManager.LoadoutChanged -= OnDependenciesChanged;

        _boundLoadoutManager = manager;
        if (_boundLoadoutManager != null)
            _boundLoadoutManager.LoadoutChanged += OnDependenciesChanged;
    }

    private void OnDependenciesChanged()
    {
        if (!SanitizeRuntimeAffixes(notify: false))
            ApplyRuntimeEntries();

        AffixesChanged?.Invoke();
    }

    private bool SanitizeRuntimeAffixes(bool notify)
    {
        ResolveReferences();
        RebuildRuntimeStateLookup();
        RebuildRuntimeSlotStateLookup();

        _equippedCards.Clear();
        loadoutManager?.CollectEquippedCards(_equippedCards, includeDerives: true);

        var equippedCardIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < _equippedCards.Count; i++)
        {
            AbilityCardDefinitionSO card = _equippedCards[i];
            if (card != null && !string.IsNullOrEmpty(card.CardId))
                equippedCardIds.Add(card.CardId);
        }

        bool changed = false;
        for (int i = runtimeAffixes.Count - 1; i >= 0; i--)
        {
            AbilityCardRuntimeAffixState state = runtimeAffixes[i];
            string cardId = AbilityCardIdUtility.NormalizeId(state != null ? state.cardId : null);
            if (string.IsNullOrEmpty(cardId) || !equippedCardIds.Contains(cardId))
            {
                runtimeAffixes.RemoveAt(i);
                changed = true;
                continue;
            }

            if (!collectionManager.TryGetCardById(cardId, out AbilityCardDefinitionSO card) || card == null)
            {
                runtimeAffixes.RemoveAt(i);
                changed = true;
                continue;
            }

            if (state.equippedAffixIds == null)
            {
                state.equippedAffixIds = new List<string>();
                changed = true;
            }

            var seenAffixIds = new HashSet<string>(StringComparer.Ordinal);
            for (int affixIndex = state.equippedAffixIds.Count - 1; affixIndex >= 0; affixIndex--)
            {
                string affixId = AbilityCardIdUtility.NormalizeId(state.equippedAffixIds[affixIndex]);
                if (string.IsNullOrEmpty(affixId) ||
                    !seenAffixIds.Add(affixId) ||
                    !AbilityCardEntryCollector.TryResolveRecord(card, collectionManager, affixId, state.equippedAffixIds, out AbilityCardAffixRecord record) ||
                    record == null ||
                    !record.isAvailable)
                {
                    state.equippedAffixIds.RemoveAt(affixIndex);
                    changed = true;
                    continue;
                }

                state.equippedAffixIds[affixIndex] = affixId;
            }

            while (GetEquippedAffixCount(card, state.equippedAffixIds, includeBase: true) > GetMaxAffixSlotCount(card) &&
                   state.equippedAffixIds.Count > 0)
            {
                state.equippedAffixIds.RemoveAt(state.equippedAffixIds.Count - 1);
                changed = true;
            }
        }

        for (int i = runtimeAffixSlots.Count - 1; i >= 0; i--)
        {
            AbilityCardRuntimeAffixSlotState slotState = runtimeAffixSlots[i];
            string cardId = AbilityCardIdUtility.NormalizeId(slotState != null ? slotState.cardId : null);
            if (string.IsNullOrEmpty(cardId) || !equippedCardIds.Contains(cardId))
            {
                runtimeAffixSlots.RemoveAt(i);
                changed = true;
            }
        }

        RebuildRuntimeStateLookup();
        RebuildRuntimeSlotStateLookup();
        ApplyRuntimeEntries();

        if (changed && notify)
            AffixesChanged?.Invoke();

        return changed;
    }

    private void ApplyRuntimeEntries()
    {
        if (combatEntryController == null)
            return;

        _appliedBoundEntries.Clear();
        _equippedCards.Clear();
        loadoutManager?.CollectEquippedCards(_equippedCards, includeDerives: true);

        for (int cardIndex = 0; cardIndex < _equippedCards.Count; cardIndex++)
        {
            AbilityCardDefinitionSO card = _equippedCards[cardIndex];
            if (card == null)
                continue;

            GetEquippedAffixIds(card, _equippedAffixIdBuffer);
            AbilityCardEntryCollector.CollectRuntimeBoundEntries(card, collectionManager, _equippedAffixIdBuffer, _boundEntryBuffer);
            for (int entryIndex = 0; entryIndex < _boundEntryBuffer.Count; entryIndex++)
            {
                CombatBoundEntry boundEntry = _boundEntryBuffer[entryIndex];
                if (boundEntry.IsValid)
                    _appliedBoundEntries.Add(boundEntry);
            }
        }

        combatEntryController.RemoveSource(RuntimeAffixEntrySourceId);
        if (_appliedBoundEntries.Count > 0)
            combatEntryController.SetBoundEntrySource(RuntimeAffixEntrySourceId, _appliedBoundEntries);
    }

    private void ClearRuntimeEntries()
    {
        if (combatEntryController != null)
            combatEntryController.RemoveSource(RuntimeAffixEntrySourceId);
    }

    private void RebuildRuntimeStateLookup()
    {
        _stateByCardId.Clear();
        if (runtimeAffixes == null)
            runtimeAffixes = new List<AbilityCardRuntimeAffixState>();

        for (int i = 0; i < runtimeAffixes.Count; i++)
        {
            AbilityCardRuntimeAffixState state = runtimeAffixes[i];
            if (state == null)
                continue;

            string cardId = AbilityCardIdUtility.NormalizeId(state.cardId);
            if (string.IsNullOrEmpty(cardId) || _stateByCardId.ContainsKey(cardId))
                continue;

            state.cardId = cardId;
            if (state.equippedAffixIds == null)
                state.equippedAffixIds = new List<string>();
            _stateByCardId.Add(cardId, state);
        }
    }

    private void RebuildRuntimeSlotStateLookup()
    {
        _slotStateByCardId.Clear();
        if (runtimeAffixSlots == null)
            runtimeAffixSlots = new List<AbilityCardRuntimeAffixSlotState>();

        for (int i = 0; i < runtimeAffixSlots.Count; i++)
        {
            AbilityCardRuntimeAffixSlotState state = runtimeAffixSlots[i];
            if (state == null)
                continue;

            string cardId = AbilityCardIdUtility.NormalizeId(state.cardId);
            if (string.IsNullOrEmpty(cardId) || _slotStateByCardId.ContainsKey(cardId))
                continue;

            state.cardId = cardId;
            _slotStateByCardId.Add(cardId, state);
        }
    }

    private AbilityCardRuntimeAffixState GetOrCreateState(string cardId)
    {
        cardId = AbilityCardIdUtility.NormalizeId(cardId);
        if (_stateByCardId.TryGetValue(cardId, out AbilityCardRuntimeAffixState state) && state != null)
            return state;

        state = new AbilityCardRuntimeAffixState
        {
            cardId = cardId
        };
        runtimeAffixes.Add(state);
        _stateByCardId[cardId] = state;
        return state;
    }

    private AbilityCardRuntimeAffixSlotState GetOrCreateSlotState(string cardId)
    {
        cardId = AbilityCardIdUtility.NormalizeId(cardId);
        if (_slotStateByCardId.TryGetValue(cardId, out AbilityCardRuntimeAffixSlotState state) && state != null)
            return state;

        state = new AbilityCardRuntimeAffixSlotState
        {
            cardId = cardId
        };
        runtimeAffixSlots.Add(state);
        _slotStateByCardId[cardId] = state;
        return state;
    }

    private int GetEquippedAffixCount(
        AbilityCardDefinitionSO card,
        IReadOnlyCollection<string> equippedAffixIds,
        bool includeBase)
    {
        if (card == null)
            return 0;

        AbilityCardEntryCollector.CollectRecords(card, collectionManager, _recordBuffer, equippedAffixIds);
        int count = 0;
        for (int i = 0; i < _recordBuffer.Count; i++)
        {
            AbilityCardAffixRecord record = _recordBuffer[i];
            if (record == null || !record.isEquipped)
                continue;
            if (!includeBase && record.isBase)
                continue;

                count++;
        }

        return count;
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
}
