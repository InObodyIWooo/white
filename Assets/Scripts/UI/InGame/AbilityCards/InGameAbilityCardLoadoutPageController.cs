using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class InGameAbilityCardLoadoutPageController : MonoBehaviour
{
    [SerializeField] private AbilityCardCollectionManager collectionManager;
    [SerializeField] private AbilityCardLoadoutManager loadoutManager;
    [SerializeField] private bool autoResolveManagers = true;

    [Header("Slot Roots")]
    [SerializeField] private GameObject comboSlotRoot;
    [SerializeField] private GameObject skill1SlotRoot;
    [SerializeField] private GameObject skill2SlotRoot;
    [SerializeField] private GameObject comboDeriveSlotRoot;
    [SerializeField] private GameObject skill1DeriveSlotRoot;
    [SerializeField] private GameObject skill2DeriveSlotRoot;

    [Header("UI")]
    [SerializeField] private AbilityCardUiController uiController;
    [SerializeField] private bool autoResolveUiController = true;
    [SerializeField] private TMP_Text statusText;

    private readonly List<AbilityCardDefinitionSO> _pickerCards = new();
    private AbilityCardCollectionManager _boundCollectionManager;
    private AbilityCardLoadoutManager _boundLoadoutManager;
    private AbilityCardUiController _boundUiController;
    private AbilityCardDefinitionSO _selectedCard;
    private AbilityCardSlotType _pendingPickerSlot;
    private bool _pendingPickerIsDerive;
    private bool _uiWired;

    private Button _comboSlotButton;
    private Button _skill1SlotButton;
    private Button _skill2SlotButton;
    private Button _comboDeriveSlotButton;
    private Button _skill1DeriveSlotButton;
    private Button _skill2DeriveSlotButton;

    private AbilityCardView _comboSlotView;
    private AbilityCardView _skill1SlotView;
    private AbilityCardView _skill2SlotView;
    private AbilityCardView _comboDeriveSlotView;
    private AbilityCardView _skill1DeriveSlotView;
    private AbilityCardView _skill2DeriveSlotView;
    private bool _wasPageContentVisible;

    private void OnEnable()
    {
        ResolveManagers();
        ResolveUiController();
        ResolveSlotReferences();
        WireUiIfNeeded();
        BindManagers();
        BindUiController(uiController);
        PlayerController.Spawned += OnPlayerSpawned;
        GameLocalizationService.Instance.LanguageChanged += OnLanguageChanged;
        RefreshAll();
        _wasPageContentVisible = IsPageContentVisible();
    }

    private void OnDisable()
    {
        PlayerController.Spawned -= OnPlayerSpawned;
        BindCollectionManager(null);
        BindLoadoutManager(null);
        BindUiController(null);
        if (GameLocalizationService.HasInstance)
            GameLocalizationService.Instance.LanguageChanged -= OnLanguageChanged;
        _wasPageContentVisible = false;
    }

    private void LateUpdate()
    {
        bool isVisible = IsPageContentVisible();
        if (isVisible == _wasPageContentVisible)
            return;

        _wasPageContentVisible = isVisible;
        if (!isVisible)
            return;

        ResolveManagers();
        ResolveUiController();
        ResolveSlotReferences();
        BindManagers();
        BindUiController(uiController);
        RefreshAll();
    }

    private void RefreshAll()
    {
        RefreshSlotViews();
    }

    private void RefreshSlotViews()
    {
        RefreshMainSlotView(_comboSlotView, AbilityCardSlotType.Combo);
        RefreshMainSlotView(_skill1SlotView, AbilityCardSlotType.Skill1);
        RefreshMainSlotView(_skill2SlotView, AbilityCardSlotType.Skill2);

        RefreshDeriveSlotView(_comboDeriveSlotView, AbilityCardSlotType.Combo);
        RefreshDeriveSlotView(_skill1DeriveSlotView, AbilityCardSlotType.Skill1);
        RefreshDeriveSlotView(_skill2DeriveSlotView, AbilityCardSlotType.Skill2);
    }

    private void RefreshMainSlotView(AbilityCardView view, AbilityCardSlotType slot)
    {
        AbilityCardDefinitionSO card = loadoutManager != null ? loadoutManager.GetEquippedMainCard(slot) : null;
        RefreshSlotCardView(view, card);
    }

    private void RefreshDeriveSlotView(AbilityCardView view, AbilityCardSlotType slot)
    {
        AbilityCardDefinitionSO card = loadoutManager != null ? loadoutManager.GetEquippedPrimaryDeriveCard(slot) : null;
        RefreshSlotCardView(view, card);
    }

    private void RefreshSlotCardView(AbilityCardView view, AbilityCardDefinitionSO card)
    {
        if (view == null)
            return;

        if (card == null)
        {
            view.gameObject.SetActive(false);
            return;
        }

        view.gameObject.SetActive(true);
        AbilityCardCollectionState state = collectionManager != null
            ? collectionManager.GetCardState(card)
            : AbilityCardCollectionState.Unlocked;

        view.SetCard(
            card,
            state,
            selected: card == _selectedCard,
            interactable: true,
            placeholderText: string.Empty,
            revealMode: AbilityCardRevealMode.None,
            initializationMode: AbilityCardViewInitializationMode.FrontOnly);
    }

    private void OpenMainCardPicker(AbilityCardSlotType slot, string title)
    {
        if (uiController == null)
        {
            SetStatus(GameLocalizationService.Instance.Get("ability.ui_controller_missing", "Ability card UI controller missing."));
            return;
        }

        BuildAvailableMainCards(slot, _pickerCards);
        if (_pickerCards.Count == 0)
        {
            SetStatus(GameLocalizationService.Instance.Format("ability.no_available_cards_format", "No available cards for {0}.", title));
            return;
        }

        _pendingPickerSlot = slot;
        _pendingPickerIsDerive = false;
        uiController.OpenPicker(_pickerCards, title, AbilityCardPickerMode.Custom, autoSelectFirst: true);
    }

    private void OpenDeriveCardPicker(AbilityCardSlotType slot, string title)
    {
        if (uiController == null)
        {
            SetStatus(GameLocalizationService.Instance.Get("ability.ui_controller_missing", "Ability card UI controller missing."));
            return;
        }

        AbilityCardDefinitionSO ownerCard = loadoutManager != null ? loadoutManager.GetEquippedMainCard(slot) : null;
        if (ownerCard == null)
        {
            SetStatus(GameLocalizationService.Instance.Get("ability.equip_main_first", "Equip the main card first."));
            return;
        }

        BuildAvailableDeriveCards(slot, _pickerCards);
        if (_pickerCards.Count == 0)
        {
            SetStatus(GameLocalizationService.Instance.Format("ability.no_derive_cards_format", "No derive cards available for {0}.", ownerCard.DisplayName));
            return;
        }

        _pendingPickerSlot = slot;
        _pendingPickerIsDerive = true;
        uiController.OpenPicker(_pickerCards, title, AbilityCardPickerMode.Custom, autoSelectFirst: true);
    }

    private void BuildAvailableMainCards(AbilityCardSlotType slot, List<AbilityCardDefinitionSO> results)
    {
        results.Clear();
        if (collectionManager == null)
            return;

        IReadOnlyList<AbilityCardDefinitionSO> cards = collectionManager.AllCards;
        for (int i = 0; i < cards.Count; i++)
        {
            AbilityCardDefinitionSO card = cards[i];
            if (card == null || !collectionManager.IsCardUnlocked(card))
                continue;
            if (!IsMainCardCompatible(slot, card))
                continue;

            results.Add(card);
        }
    }

    private void BuildAvailableDeriveCards(AbilityCardSlotType slot, List<AbilityCardDefinitionSO> results)
    {
        results.Clear();
        AbilityCardDefinitionSO ownerCard = loadoutManager != null ? loadoutManager.GetEquippedMainCard(slot) : null;
        if (ownerCard == null || ownerCard.deriveCards == null)
            return;

        for (int i = 0; i < ownerCard.deriveCards.Length; i++)
        {
            AbilityCardDefinitionSO deriveCard = ownerCard.deriveCards[i];
            if (deriveCard == null)
                continue;
            if (collectionManager != null && !collectionManager.IsCardUnlocked(deriveCard))
                continue;

            results.Add(deriveCard);
        }
    }

    private static bool IsMainCardCompatible(AbilityCardSlotType slot, AbilityCardDefinitionSO card)
    {
        if (card == null)
            return false;

        return slot == AbilityCardSlotType.Combo
            ? card.kind == AbilityCardKind.Combo
            : card.kind == AbilityCardKind.Skill;
    }

    private void OnPickerCardConfirmed(AbilityCardDefinitionSO card)
    {
        if (loadoutManager == null || card == null)
            return;

        bool changed = _pendingPickerIsDerive
            ? loadoutManager.EquipPrimaryDeriveCard(_pendingPickerSlot, card)
            : loadoutManager.EquipMainCard(_pendingPickerSlot, card);

        if (!changed)
        {
            SetStatus(_pendingPickerIsDerive
                ? GameLocalizationService.Instance.Get("ability.derive_equip_failed", "Derive card equip failed.")
                : GameLocalizationService.Instance.Get("ability.main_equip_failed", "Main card equip failed."));
            return;
        }

        _selectedCard = card;
        string slotLabel = _pendingPickerIsDerive ? GetDeriveSlotLabel(_pendingPickerSlot) : GetMainSlotTitle(_pendingPickerSlot);
        SetStatus(GameLocalizationService.Instance.Format("ability.equipped_to_slot_format", "Equipped {0} to {1}.", card.DisplayName, slotLabel));
        uiController.PickerPanel?.Close();
        RefreshAll();
    }

    private void OnComboSlotButtonClicked()
    {
        OpenMainCardPicker(AbilityCardSlotType.Combo, GetMainSlotTitle(AbilityCardSlotType.Combo));
    }

    private void OnSkill1SlotButtonClicked()
    {
        OpenMainCardPicker(AbilityCardSlotType.Skill1, GetMainSlotTitle(AbilityCardSlotType.Skill1));
    }

    private void OnSkill2SlotButtonClicked()
    {
        OpenMainCardPicker(AbilityCardSlotType.Skill2, GetMainSlotTitle(AbilityCardSlotType.Skill2));
    }

    private void OnComboDeriveSlotButtonClicked()
    {
        OpenDeriveCardPicker(AbilityCardSlotType.Combo, GetDeriveSlotTitle(AbilityCardSlotType.Combo));
    }

    private void OnSkill1DeriveSlotButtonClicked()
    {
        OpenDeriveCardPicker(AbilityCardSlotType.Skill1, GetDeriveSlotTitle(AbilityCardSlotType.Skill1));
    }

    private void OnSkill2DeriveSlotButtonClicked()
    {
        OpenDeriveCardPicker(AbilityCardSlotType.Skill2, GetDeriveSlotTitle(AbilityCardSlotType.Skill2));
    }

    private void OnMainSlotCardClicked(AbilityCardView view)
    {
        _selectedCard = view != null ? view.Card : null;
        RefreshAll();
    }

    private void OnDeriveSlotCardClicked(AbilityCardView view)
    {
        _selectedCard = view != null ? view.Card : null;
        RefreshAll();
    }

    private void ResolveManagers()
    {
        if (!autoResolveManagers)
            return;

        if (collectionManager == null)
            collectionManager = GetComponentInParent<AbilityCardCollectionManager>();
        if (collectionManager == null)
            collectionManager = FindObjectOfType<AbilityCardCollectionManager>(true);

        if (loadoutManager == null)
            loadoutManager = GetComponentInParent<AbilityCardLoadoutManager>();
        if (loadoutManager == null)
            loadoutManager = FindObjectOfType<AbilityCardLoadoutManager>(true);
    }

    private void ResolveUiController()
    {
        if (uiController != null || !autoResolveUiController)
            return;

        uiController = GetComponentInParent<AbilityCardUiController>();
        if (uiController == null)
            uiController = FindObjectOfType<AbilityCardUiController>(true);
    }

    private void ResolveSlotReferences()
    {
        ResolveSlotReference(comboSlotRoot, ref _comboSlotButton, ref _comboSlotView);
        ResolveSlotReference(skill1SlotRoot, ref _skill1SlotButton, ref _skill1SlotView);
        ResolveSlotReference(skill2SlotRoot, ref _skill2SlotButton, ref _skill2SlotView);
        ResolveSlotReference(comboDeriveSlotRoot, ref _comboDeriveSlotButton, ref _comboDeriveSlotView);
        ResolveSlotReference(skill1DeriveSlotRoot, ref _skill1DeriveSlotButton, ref _skill1DeriveSlotView);
        ResolveSlotReference(skill2DeriveSlotRoot, ref _skill2DeriveSlotButton, ref _skill2DeriveSlotView);
    }

    private void WireUiIfNeeded()
    {
        if (_uiWired)
            return;

        WireSlotButton(_comboSlotButton, OnComboSlotButtonClicked);
        WireSlotButton(_skill1SlotButton, OnSkill1SlotButtonClicked);
        WireSlotButton(_skill2SlotButton, OnSkill2SlotButtonClicked);
        WireSlotButton(_comboDeriveSlotButton, OnComboDeriveSlotButtonClicked);
        WireSlotButton(_skill1DeriveSlotButton, OnSkill1DeriveSlotButtonClicked);
        WireSlotButton(_skill2DeriveSlotButton, OnSkill2DeriveSlotButtonClicked);

        WireCardView(_comboSlotView, OnMainSlotCardClicked);
        WireCardView(_skill1SlotView, OnMainSlotCardClicked);
        WireCardView(_skill2SlotView, OnMainSlotCardClicked);
        WireCardView(_comboDeriveSlotView, OnDeriveSlotCardClicked);
        WireCardView(_skill1DeriveSlotView, OnDeriveSlotCardClicked);
        WireCardView(_skill2DeriveSlotView, OnDeriveSlotCardClicked);

        _uiWired = true;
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
            _boundCollectionManager.CollectionChanged -= OnManagersChanged;

        _boundCollectionManager = manager;
        if (_boundCollectionManager != null)
            _boundCollectionManager.CollectionChanged += OnManagersChanged;
    }

    private void BindLoadoutManager(AbilityCardLoadoutManager manager)
    {
        if (_boundLoadoutManager == manager)
            return;

        if (_boundLoadoutManager != null)
            _boundLoadoutManager.LoadoutChanged -= OnManagersChanged;

        _boundLoadoutManager = manager;
        if (_boundLoadoutManager != null)
            _boundLoadoutManager.LoadoutChanged += OnManagersChanged;
    }

    private void BindUiController(AbilityCardUiController controller)
    {
        if (_boundUiController == controller)
            return;

        if (_boundUiController != null)
            _boundUiController.PickerCardConfirmed -= OnPickerCardConfirmed;

        _boundUiController = controller;
        if (_boundUiController != null)
            _boundUiController.PickerCardConfirmed += OnPickerCardConfirmed;
    }

    private void OnManagersChanged()
    {
        RefreshAll();
    }

    private void OnPlayerSpawned(PlayerController _)
    {
        ResolveManagers();
        ResolveUiController();
        BindManagers();
        BindUiController(uiController);
        RefreshAll();
    }

    private void OnInspectRequested(AbilityCardView view)
    {
        if (view == null || view.Card == null)
            return;

        ResolveUiController();
        if (uiController == null || !uiController.OpenAffixEquippedBrowse(view.Card))
            return;

        _selectedCard = view.Card;
        SetStatus(GameLocalizationService.Instance.Format("ability.opened_affix_view_format", "Opened affix view: {0}", view.Card.DisplayName));
    }

    private void SetStatus(string value)
    {
        if (statusText != null)
            statusText.text = value ?? string.Empty;
    }

    private static string GetDeriveSlotLabel(AbilityCardSlotType slot)
    {
        return slot switch
        {
            AbilityCardSlotType.Combo => GameLocalizationService.Instance.Get("page.combo_derive", "Combo Derive"),
            AbilityCardSlotType.Skill1 => GameLocalizationService.Instance.Get("page.skill1_derive", "Skill 1 Derive"),
            AbilityCardSlotType.Skill2 => GameLocalizationService.Instance.Get("page.skill2_derive", "Skill 2 Derive"),
            _ => GameLocalizationService.Instance.Get("ability.derive_generic", "Derive")
        };
    }

    private static string GetMainSlotTitle(AbilityCardSlotType slot)
    {
        return slot switch
        {
            AbilityCardSlotType.Combo => GameLocalizationService.Instance.Get("page.combo", "Combo"),
            AbilityCardSlotType.Skill1 => GameLocalizationService.Instance.Get("page.skill1", "Skill 1"),
            AbilityCardSlotType.Skill2 => GameLocalizationService.Instance.Get("page.skill2", "Skill 2"),
            _ => GameLocalizationService.Instance.Get("ability.card_generic", "Ability Card")
        };
    }

    private static string GetDeriveSlotTitle(AbilityCardSlotType slot)
    {
        return slot switch
        {
            AbilityCardSlotType.Combo => GameLocalizationService.Instance.Get("page.combo_derive", "Combo Derive"),
            AbilityCardSlotType.Skill1 => GameLocalizationService.Instance.Get("page.skill1_derive", "Skill 1 Derive"),
            AbilityCardSlotType.Skill2 => GameLocalizationService.Instance.Get("page.skill2_derive", "Skill 2 Derive"),
            _ => GameLocalizationService.Instance.Get("ability.derive_generic", "Derive")
        };
    }

    private void OnLanguageChanged(GameLanguage _)
    {
        RefreshAll();
    }

    private static void ResolveSlotReference(GameObject root, ref Button button, ref AbilityCardView cardView)
    {
        if (root == null)
        {
            button = null;
            cardView = null;
            return;
        }

        Transform rootTransform = root.transform;
        button = null;
        cardView = null;

        for (int i = 0; i < rootTransform.childCount; i++)
        {
            Transform child = rootTransform.GetChild(i);
            if (button == null)
                button = child.GetComponent<Button>();
            if (cardView == null)
                cardView = child.GetComponent<AbilityCardView>();
        }
    }

    private bool IsPageContentVisible()
    {
        bool hasAnyRoot = comboSlotRoot != null ||
                          skill1SlotRoot != null ||
                          skill2SlotRoot != null ||
                          comboDeriveSlotRoot != null ||
                          skill1DeriveSlotRoot != null ||
                          skill2DeriveSlotRoot != null;

        if (hasAnyRoot)
        {
            return (comboSlotRoot != null && comboSlotRoot.activeInHierarchy) ||
                   (skill1SlotRoot != null && skill1SlotRoot.activeInHierarchy) ||
                   (skill2SlotRoot != null && skill2SlotRoot.activeInHierarchy) ||
                   (comboDeriveSlotRoot != null && comboDeriveSlotRoot.activeInHierarchy) ||
                   (skill1DeriveSlotRoot != null && skill1DeriveSlotRoot.activeInHierarchy) ||
                   (skill2DeriveSlotRoot != null && skill2DeriveSlotRoot.activeInHierarchy);
        }

        return gameObject.activeInHierarchy;
    }

    private void WireSlotButton(Button button, UnityEngine.Events.UnityAction handler)
    {
        if (button == null || handler == null)
            return;

        button.onClick.RemoveListener(handler);
        button.onClick.AddListener(handler);
    }

    private void WireCardView(AbilityCardView view, System.Action<AbilityCardView> clickHandler)
    {
        if (view == null)
            return;

        view.Clicked -= clickHandler;
        view.Clicked += clickHandler;
        view.InspectRequested -= OnInspectRequested;
        view.InspectRequested += OnInspectRequested;
    }
}
