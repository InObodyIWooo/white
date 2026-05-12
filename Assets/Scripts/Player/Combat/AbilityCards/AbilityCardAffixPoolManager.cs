using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class AbilityCardAffixPoolManager : MonoBehaviour
{
    [SerializeField] private AbilityCardCollectionManager collectionManager;
    [SerializeField] private AbilityCardLoadoutManager loadoutManager;
    [SerializeField] private AbilityCardRuntimeAffixManager runtimeAffixManager;
    [SerializeField] private bool autoResolveReferences = true;
    [SerializeField] private RandomStream randomStream = RandomStream.Loot;

    [Header("Runtime Pool")]
    [SerializeField] private List<AbilityCardAffixPoolEntry> affixPool = new();

    public IReadOnlyList<AbilityCardAffixPoolEntry> AffixPool => affixPool;
    public bool HasAvailableAffixes => affixPool != null && affixPool.Count > 0;

    public event Action PoolChanged; 

    private readonly List<AbilityCardDefinitionSO> _equippedCards = new();
    private readonly List<AbilityCardAffixRecord> _recordBuffer = new();
    private readonly List<string> _equippedAffixIdBuffer = new();
    private readonly Dictionary<string, AbilityCardAffixPoolEntry> _poolByAffixId = new(StringComparer.Ordinal);

    private AbilityCardCollectionManager _boundCollectionManager;
    private AbilityCardLoadoutManager _boundLoadoutManager;
    private AbilityCardRuntimeAffixManager _boundRuntimeAffixManager;

    private void Awake()
    {
        ResolveReferences();
        RebuildPool(notify: false);
    }

    private void OnEnable()
    {
        ResolveReferences();
        BindManagers();
        RebuildPool(notify: false);
    }

    private void OnDisable()
    {
        BindCollectionManager(null);
        BindLoadoutManager(null);
        BindRuntimeAffixManager(null);
    }

    public void RebuildPool(bool notify = true)
    {
        ResolveReferences();

        affixPool.Clear();
        _poolByAffixId.Clear();
        _equippedCards.Clear();

        loadoutManager?.CollectEquippedCards(_equippedCards, includeDerives: true);
        for (int cardIndex = 0; cardIndex < _equippedCards.Count; cardIndex++)
        {
            AbilityCardDefinitionSO card = _equippedCards[cardIndex];
            if (card == null)
                continue;

            _equippedAffixIdBuffer.Clear();
            runtimeAffixManager?.GetEquippedAffixIds(card, _equippedAffixIdBuffer);
            AbilityCardEntryCollector.CollectRecords(card, collectionManager, _recordBuffer, _equippedAffixIdBuffer);

            for (int recordIndex = 0; recordIndex < _recordBuffer.Count; recordIndex++)
            {
                AbilityCardAffixRecord record = _recordBuffer[recordIndex];
                if (record == null || !record.isAvailable || record.Entry == null)
                    continue;

                string affixId = record.AffixId;
                if (string.IsNullOrEmpty(affixId))
                    continue;

                if (!_poolByAffixId.TryGetValue(affixId, out AbilityCardAffixPoolEntry poolEntry))
                {
                    poolEntry = new AbilityCardAffixPoolEntry
                    {
                        affixId = affixId,
                        entry = record.Entry,
                        weight = 0
                    };
                    _poolByAffixId.Add(affixId, poolEntry);
                    affixPool.Add(poolEntry);
                }

                poolEntry.weight = Mathf.Max(1, poolEntry.weight + 1);
                poolEntry.AddSourceCard(card.CardId);
            }
        }

        affixPool.Sort(static (left, right) =>
            string.Compare(left != null ? left.AffixId : string.Empty, right != null ? right.AffixId : string.Empty, StringComparison.Ordinal));

        if (notify)
            PoolChanged?.Invoke();
    }

    public bool TryRollAffix(out CombatEntrySO entry)
    {
        if (TryRollAffix(out AbilityCardAffixPoolEntry poolEntry))
        {
            entry = poolEntry.entry;
            return entry != null;
        }

        entry = null;
        return false;
    }

    public bool TryRollAffix(out AbilityCardAffixPoolEntry entry)
    {
        if (affixPool == null || affixPool.Count == 0)
            RebuildPool(notify: false);

        if (affixPool == null || affixPool.Count == 0)
        {
            entry = null;
            return false;
        }

        int totalWeight = 0;
        for (int i = 0; i < affixPool.Count; i++)
        {
            AbilityCardAffixPoolEntry candidate = affixPool[i];
            if (candidate == null || candidate.entry == null)
                continue;

            totalWeight += Mathf.Max(1, candidate.weight);
        }

        if (totalWeight <= 0)
        {
            entry = null;
            return false;
        }

        int roll = RandomManager.RangeInt(0, totalWeight, randomStream);
        int cursor = 0;
        for (int i = 0; i < affixPool.Count; i++)
        {
            AbilityCardAffixPoolEntry candidate = affixPool[i];
            if (candidate == null || candidate.entry == null)
                continue;

            cursor += Mathf.Max(1, candidate.weight);
            if (roll < cursor)
            {
                entry = candidate;
                return true;
            }
        }

        entry = affixPool[affixPool.Count - 1];
        return entry != null && entry.entry != null;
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

        if (runtimeAffixManager == null)
            runtimeAffixManager = GetComponentInParent<AbilityCardRuntimeAffixManager>();
        if (runtimeAffixManager == null)
            runtimeAffixManager = FindObjectOfType<AbilityCardRuntimeAffixManager>(true);
    }

    private void BindManagers()
    {
        BindCollectionManager(collectionManager);
        BindLoadoutManager(loadoutManager);
        BindRuntimeAffixManager(runtimeAffixManager);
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

    private void BindRuntimeAffixManager(AbilityCardRuntimeAffixManager manager)
    {
        if (_boundRuntimeAffixManager == manager)
            return;

        if (_boundRuntimeAffixManager != null)
            _boundRuntimeAffixManager.AffixesChanged -= OnDependenciesChanged;

        _boundRuntimeAffixManager = manager;
        if (_boundRuntimeAffixManager != null)
            _boundRuntimeAffixManager.AffixesChanged += OnDependenciesChanged;
    }

    private void OnDependenciesChanged()
    {
        RebuildPool(notify: true);
    }
}
