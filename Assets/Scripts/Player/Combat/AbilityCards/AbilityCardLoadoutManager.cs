using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class AbilityCardLoadoutManager : MonoBehaviour
{
    [SerializeField] private AbilityCardCollectionManager collectionManager;
    [SerializeField] private bool autoResolveCollectionManager = true;
    [SerializeField] private bool autoLoadStateFromSelectedSlot = true;
    [SerializeField] private bool autoSaveStateToSelectedSlot = true;

    [Header("Equipped Main Cards")]
    [SerializeField] private AbilityCardDefinitionSO equippedComboCard;
    [SerializeField] private AbilityCardDefinitionSO equippedSkillCard1;
    [SerializeField] private AbilityCardDefinitionSO equippedSkillCard2;

    [Header("Equipped Derive Cards")]
    [SerializeField] private List<AbilityCardDefinitionSO> equippedComboDeriveCards = new();
    [SerializeField] private List<AbilityCardDefinitionSO> equippedSkill1DeriveCards = new();
    [SerializeField] private List<AbilityCardDefinitionSO> equippedSkill2DeriveCards = new();

    public event Action LoadoutChanged;

    public AbilityCardDefinitionSO EquippedComboCard => equippedComboCard;
    public AbilityCardDefinitionSO EquippedSkillCard1 => equippedSkillCard1;
    public AbilityCardDefinitionSO EquippedSkillCard2 => equippedSkillCard2;
    public IReadOnlyList<AbilityCardDefinitionSO> EquippedComboDeriveCards => equippedComboDeriveCards;
    public IReadOnlyList<AbilityCardDefinitionSO> EquippedSkill1DeriveCards => equippedSkill1DeriveCards;
    public IReadOnlyList<AbilityCardDefinitionSO> EquippedSkill2DeriveCards => equippedSkill2DeriveCards;

    private AbilityCardCollectionManager _boundCollectionManager;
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
        BindCollectionManager(collectionManager);
        ValidateLoadoutAgainstCollection(notify: false);
    }

    private void OnDisable()
    {
        BindCollectionManager(null);
    }

    public void SetCollectionManager(AbilityCardCollectionManager value)
    {
        collectionManager = value;
        BindCollectionManager(collectionManager);
        ValidateLoadoutAgainstCollection(notify: true);
    }

    public AbilityCardDefinitionSO GetEquippedMainCard(AbilityCardSlotType slot)
    {
        return slot switch
        {
            AbilityCardSlotType.Combo => equippedComboCard,
            AbilityCardSlotType.Skill1 => equippedSkillCard1,
            AbilityCardSlotType.Skill2 => equippedSkillCard2,
            _ => null
        };
    }

    public IReadOnlyList<AbilityCardDefinitionSO> GetEquippedDeriveCards(AbilityCardSlotType slot)
    {
        return slot switch
        {
            AbilityCardSlotType.Combo => equippedComboDeriveCards,
            AbilityCardSlotType.Skill1 => equippedSkill1DeriveCards,
            AbilityCardSlotType.Skill2 => equippedSkill2DeriveCards,
            _ => Array.Empty<AbilityCardDefinitionSO>()
        };
    }

    public AbilityCardDefinitionSO GetEquippedPrimaryDeriveCard(AbilityCardSlotType slot)
    {
        IReadOnlyList<AbilityCardDefinitionSO> derives = GetEquippedDeriveCards(slot);
        return derives != null && derives.Count > 0 ? derives[0] : null;
    }

    public void CollectEquippedCards(List<AbilityCardDefinitionSO> results, bool includeDerives = true)
    {
        if (results == null)
            return;

        results.Clear();
        AddUnique(results, equippedComboCard);
        AddUnique(results, equippedSkillCard1);
        AddUnique(results, equippedSkillCard2);

        if (!includeDerives)
            return;

        AddUnique(results, equippedComboDeriveCards);
        AddUnique(results, equippedSkill1DeriveCards);
        AddUnique(results, equippedSkill2DeriveCards);
    }

    public bool IsDeriveCardEquipped(AbilityCardSlotType slot, AbilityCardDefinitionSO deriveCard)
    {
        if (deriveCard == null)
            return false;

        List<AbilityCardDefinitionSO> derives = GetMutableDeriveList(slot);
        if (derives == null)
            return false;

        for (int i = 0; i < derives.Count; i++)
        {
            if (derives[i] == deriveCard)
                return true;
        }

        return false;
    }

    public bool EquipMainCard(AbilityCardSlotType slot, AbilityCardDefinitionSO card)
    {
        EnsureCollectionManager();
        if (!IsValidMainCardForSlot(slot, card))
            return false;

        bool changed = false;
        switch (slot)
        {
            case AbilityCardSlotType.Combo:
                if (equippedComboCard != card)
                {
                    equippedComboCard = card;
                    changed = true;
                }
                break;

            case AbilityCardSlotType.Skill1:
                if (card != null && equippedSkillCard2 == card)
                {
                    equippedSkillCard2 = null;
                    equippedSkill2DeriveCards.Clear();
                    changed = true;
                }

                if (equippedSkillCard1 != card)
                {
                    equippedSkillCard1 = card;
                    changed = true;
                }
                break;

            case AbilityCardSlotType.Skill2:
                if (card != null && equippedSkillCard1 == card)
                {
                    equippedSkillCard1 = null;
                    equippedSkill1DeriveCards.Clear();
                    changed = true;
                }

                if (equippedSkillCard2 != card)
                {
                    equippedSkillCard2 = card;
                    changed = true;
                }
                break;
        }

        changed |= SanitizeDeriveListForSlot(slot);
        if (!changed)
            return false;

        NotifyLoadoutChanged();
        return true;
    }

    public bool UnequipMainCard(AbilityCardSlotType slot)
    {
        return EquipMainCard(slot, null);
    }

    public bool ToggleDeriveCard(AbilityCardSlotType ownerSlot, AbilityCardDefinitionSO deriveCard)
    {
        if (deriveCard == null || deriveCard.kind != AbilityCardKind.Derive)
            return false;
        if (!IsDeriveCompatible(ownerSlot, deriveCard))
            return false;

        List<AbilityCardDefinitionSO> derives = GetMutableDeriveList(ownerSlot);
        if (derives == null)
            return false;

        for (int i = 0; i < derives.Count; i++)
        {
            if (derives[i] != deriveCard)
                continue;

            derives.RemoveAt(i);
            NotifyLoadoutChanged();
            return true;
        }

        derives.Add(deriveCard);
        NotifyLoadoutChanged();
        return true;
    }

    public bool EquipPrimaryDeriveCard(AbilityCardSlotType ownerSlot, AbilityCardDefinitionSO deriveCard)
    {
        if (deriveCard == null || deriveCard.kind != AbilityCardKind.Derive)
            return false;
        if (!IsDeriveCompatible(ownerSlot, deriveCard))
            return false;

        List<AbilityCardDefinitionSO> derives = GetMutableDeriveList(ownerSlot);
        if (derives == null)
            return false;

        if (derives.Count == 1 && derives[0] == deriveCard)
            return false;

        derives.Clear();
        derives.Add(deriveCard);
        NotifyLoadoutChanged();
        return true;
    }

    public bool UnequipPrimaryDeriveCard(AbilityCardSlotType ownerSlot)
    {
        List<AbilityCardDefinitionSO> derives = GetMutableDeriveList(ownerSlot);
        if (derives == null || derives.Count == 0)
            return false;

        derives.Clear();
        NotifyLoadoutChanged();
        return true;
    }

    public ResolvedAbilityLoadout ResolveCurrentLoadout()
    {
        EnsureCollectionManager();
        return AbilityCardResolver.Resolve(
            collectionManager,
            equippedComboCard,
            equippedSkillCard1,
            equippedSkillCard2,
            equippedComboDeriveCards,
            equippedSkill1DeriveCards,
            equippedSkill2DeriveCards);
    }

    public AbilityCardLoadoutStateData ExportStateData()
    {
        var data = new AbilityCardLoadoutStateData
        {
            equippedComboCardId = BuildCardId(equippedComboCard),
            equippedSkillCard1Id = BuildCardId(equippedSkillCard1),
            equippedSkillCard2Id = BuildCardId(equippedSkillCard2)
        };

        CopyCardIds(equippedComboDeriveCards, data.equippedComboDeriveCardIds);
        CopyCardIds(equippedSkill1DeriveCards, data.equippedSkill1DeriveCardIds);
        CopyCardIds(equippedSkill2DeriveCards, data.equippedSkill2DeriveCardIds);
        return data;
    }

    public string ExportStateJson(bool prettyPrint = false)
    {
        return JsonUtility.ToJson(ExportStateData(), prettyPrint);
    }

    public bool ImportStateJson(string json, bool notifyStateChanged = true)
    {
        return TryImportStateJsonInternal(json, notifyStateChanged, saveAfterImport: true);
    }

    private bool TryImportStateJsonInternal(string json, bool notifyStateChanged, bool saveAfterImport)
    {
        if (string.IsNullOrWhiteSpace(json))
            return false;

        AbilityCardLoadoutStateData data;
        try
        {
            data = JsonUtility.FromJson<AbilityCardLoadoutStateData>(json);
        }
        catch
        {
            return false;
        }

        if (data == null)
            return false;

        return ImportStateData(data, notifyStateChanged, saveAfterImport);
    }

    public bool ImportStateData(AbilityCardLoadoutStateData data, bool notifyStateChanged = true, bool saveAfterImport = true)
    {
        EnsureCollectionManager();
        if (collectionManager == null || data == null)
            return false;

        equippedComboCard = ResolveCardById(data.equippedComboCardId);
        equippedSkillCard1 = ResolveCardById(data.equippedSkillCard1Id);
        equippedSkillCard2 = ResolveCardById(data.equippedSkillCard2Id);

        RestoreDeriveCards(data.equippedComboDeriveCardIds, equippedComboDeriveCards);
        RestoreDeriveCards(data.equippedSkill1DeriveCardIds, equippedSkill1DeriveCards);
        RestoreDeriveCards(data.equippedSkill2DeriveCardIds, equippedSkill2DeriveCards);

        ValidateLoadoutAgainstCollection(notifyStateChanged);
        if (saveAfterImport)
            PersistStateIfNeeded();
        return true;
    }

    private bool ValidateLoadoutAgainstCollection(bool notify)
    {
        EnsureCollectionManager();
        bool changed = false;

        if (!IsValidMainCardForSlot(AbilityCardSlotType.Combo, equippedComboCard))
        {
            equippedComboCard = null;
            changed = true;
        }

        if (!IsValidMainCardForSlot(AbilityCardSlotType.Skill1, equippedSkillCard1))
        {
            equippedSkillCard1 = null;
            changed = true;
        }

        if (!IsValidMainCardForSlot(AbilityCardSlotType.Skill2, equippedSkillCard2))
        {
            equippedSkillCard2 = null;
            changed = true;
        }

        if (equippedSkillCard1 != null && equippedSkillCard1 == equippedSkillCard2)
        {
            equippedSkillCard2 = null;
            changed = true;
        }

        changed |= SanitizeDeriveListForSlot(AbilityCardSlotType.Combo);
        changed |= SanitizeDeriveListForSlot(AbilityCardSlotType.Skill1);
        changed |= SanitizeDeriveListForSlot(AbilityCardSlotType.Skill2);

        if (changed && notify)
            LoadoutChanged?.Invoke();

        return changed;
    }

    private bool SanitizeDeriveListForSlot(AbilityCardSlotType slot)
    {
        List<AbilityCardDefinitionSO> derives = GetMutableDeriveList(slot);
        if (derives == null || derives.Count == 0)
            return false;

        bool changed = false;
        for (int i = derives.Count - 1; i >= 0; i--)
        {
            AbilityCardDefinitionSO derive = derives[i];
            if (IsDeriveCompatible(slot, derive))
                continue;

            derives.RemoveAt(i);
            changed = true;
        }

        return changed;
    }

    private bool IsValidMainCardForSlot(AbilityCardSlotType slot, AbilityCardDefinitionSO card)
    {
        if (card == null)
            return true;

        EnsureCollectionManager();
        if (collectionManager != null && !collectionManager.IsCardUnlocked(card))
            return false;

        return slot switch
        {
            AbilityCardSlotType.Combo => card.kind == AbilityCardKind.Combo,
            AbilityCardSlotType.Skill1 => card.kind == AbilityCardKind.Skill,
            AbilityCardSlotType.Skill2 => card.kind == AbilityCardKind.Skill,
            _ => false
        };
    }

    private bool IsDeriveCompatible(AbilityCardSlotType slot, AbilityCardDefinitionSO deriveCard)
    {
        if (deriveCard == null || deriveCard.kind != AbilityCardKind.Derive)
            return false;

        EnsureCollectionManager();
        if (collectionManager != null && !collectionManager.IsCardUnlocked(deriveCard))
            return false;

        AbilityCardDefinitionSO ownerCard = GetEquippedMainCard(slot);
        if (ownerCard == null || ownerCard.deriveCards == null || ownerCard.deriveCards.Length == 0)
            return false;

        return ownerCard.ContainsDeriveCard(deriveCard);
    }

    private void RestoreDeriveCards(List<string> sourceIds, List<AbilityCardDefinitionSO> destination)
    {
        destination.Clear();
        if (sourceIds == null)
            return;

        for (int i = 0; i < sourceIds.Count; i++)
        {
            AbilityCardDefinitionSO card = ResolveCardById(sourceIds[i]);
            if (card != null)
                destination.Add(card);
        }
    }

    private AbilityCardDefinitionSO ResolveCardById(string cardId)
    {
        if (collectionManager == null)
            return null;
        return collectionManager.TryGetCardById(cardId, out AbilityCardDefinitionSO card) ? card : null;
    }

    private void CopyCardIds(List<AbilityCardDefinitionSO> source, List<string> destination)
    {
        destination.Clear();
        if (source == null)
            return;

        for (int i = 0; i < source.Count; i++)
        {
            string cardId = BuildCardId(source[i]);
            if (!string.IsNullOrEmpty(cardId))
                destination.Add(cardId);
        }
    }

    private static string BuildCardId(AbilityCardDefinitionSO card)
    {
        return card != null ? card.CardId : string.Empty;
    }

    private static void AddUnique(List<AbilityCardDefinitionSO> results, AbilityCardDefinitionSO card)
    {
        if (results == null || card == null || results.Contains(card))
            return;

        results.Add(card);
    }

    private static void AddUnique(List<AbilityCardDefinitionSO> results, List<AbilityCardDefinitionSO> cards)
    {
        if (results == null || cards == null)
            return;

        for (int i = 0; i < cards.Count; i++)
            AddUnique(results, cards[i]);
    }

    private void NotifyLoadoutChanged()
    {
        ValidateLoadoutAgainstCollection(notify: false);
        PersistStateIfNeeded();
        LoadoutChanged?.Invoke();
    }

    private void InitializeIfNeeded()
    {
        if (_initialized || _isInitializing)
            return;

        _isInitializing = true;
        try
        {
            EnsureCollectionManager();
            _initialized = true;

            bool loaded = false;
            if (autoLoadStateFromSelectedSlot)
            {
                GameSaveService saveService = GameSaveService.Instance;
                if (saveService != null && saveService.TryGetAbilityCardLoadoutState(out string json))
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
            {
                ValidateLoadoutAgainstCollection(notify: false);
                PersistStateIfNeeded();
            }
        }
        finally
        {
            _isInitializing = false;
        }
    }

    private void EnsureCollectionManager()
    {
        if (collectionManager != null || !autoResolveCollectionManager)
            return;

        collectionManager = GetComponentInParent<AbilityCardCollectionManager>();
        if (collectionManager == null)
            collectionManager = FindObjectOfType<AbilityCardCollectionManager>(true);
    }

    private List<AbilityCardDefinitionSO> GetMutableDeriveList(AbilityCardSlotType slot)
    {
        return slot switch
        {
            AbilityCardSlotType.Combo => equippedComboDeriveCards,
            AbilityCardSlotType.Skill1 => equippedSkill1DeriveCards,
            AbilityCardSlotType.Skill2 => equippedSkill2DeriveCards,
            _ => null
        };
    }

    private void BindCollectionManager(AbilityCardCollectionManager manager)
    {
        if (_boundCollectionManager == manager)
            return;

        if (_boundCollectionManager != null)
            _boundCollectionManager.CollectionChanged -= OnCollectionChanged;

        _boundCollectionManager = manager;
        if (_boundCollectionManager != null)
            _boundCollectionManager.CollectionChanged += OnCollectionChanged;
    }

    private void OnCollectionChanged()
    {
        ValidateLoadoutAgainstCollection(notify: true);
    }

    private void PersistStateIfNeeded()
    {
        if (!autoSaveStateToSelectedSlot)
            return;

        GameSaveService saveService = GameSaveService.Instance;
        if (saveService == null)
            return;

        string exported = ExportStateJson(false);
        string normalized = NormalizeStateJson(exported);
        int selectedSlotIndex = saveService.SelectedSlotIndex;
        if (selectedSlotIndex == _lastSyncedSlotIndex &&
            string.Equals(normalized, _lastSyncedStateJson, StringComparison.Ordinal))
        {
            return;
        }

        _lastSyncedSlotIndex = selectedSlotIndex;
        _lastSyncedStateJson = normalized;
        saveService.SaveAbilityCardLoadoutState(exported);
    }

    private static string NormalizeStateJson(string json)
    {
        return string.IsNullOrWhiteSpace(json) ? string.Empty : json.Trim();
    }
}
