using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class AbilityCardUiController : MonoBehaviour
{
    [Header("Panels")]
    [SerializeField] private AbilityCardUnlockPanelController unlockPanel;
    [SerializeField] private AbilityCardPickerPanelController pickerPanel;
    [SerializeField] private AbilityCardAffixPanelController affixPanel;
    [SerializeField] private AbilityCardIncomingAffixController incomingAffixController;
    [SerializeField] private bool autoResolvePanels = true;

    [Header("Navigation")]
    [SerializeField] private Button backButton;
    [SerializeField] private bool autoHideBackButtonWhenNoPanelOpen = true;

    [Header("Input Map")]
    [SerializeField] private bool switchToUiActionMapWhenPanelsOpen = true;
    [SerializeField] private PlayerInput playerInput;
    [SerializeField] private string gameplayActionMapName = "Player";
    [SerializeField] private string uiActionMapName = "UI";

    [Header("Managers")]
    [SerializeField] private AbilityCardCollectionManager collectionManager;
    [SerializeField] private AbilityCardLoadoutManager loadoutManager;
    [SerializeField] private AbilityCardRuntimeAffixManager runtimeAffixManager;
    [SerializeField] private bool autoResolveManagers = true;

    private readonly Queue<AbilityCardDefinitionSO> _unlockQueue = new();
    private readonly HashSet<string> _queuedUnlockCardIds = new(StringComparer.Ordinal);
    private AbilityCardUnlockPanelController _boundUnlockPanel;
    private AbilityCardPickerPanelController _boundPickerPanel;
    private AbilityCardAffixPanelController _boundAffixPanel;
    private string _cachedActionMapName = string.Empty;
    private bool _switchedActionMapByController;
    public event Action<AbilityCardDefinitionSO> PickerCardSelected;
    public event Action<AbilityCardDefinitionSO> PickerCardConfirmed;

    public AbilityCardCollectionManager CollectionManager => collectionManager;
    public AbilityCardLoadoutManager LoadoutManager => loadoutManager;
    public AbilityCardRuntimeAffixManager RuntimeAffixManager => runtimeAffixManager;
    public AbilityCardUnlockPanelController UnlockPanel => unlockPanel;
    public AbilityCardPickerPanelController PickerPanel => pickerPanel;
    public AbilityCardAffixPanelController AffixPanel => affixPanel;
    public AbilityCardIncomingAffixController IncomingAffixController => incomingAffixController;

    private void Awake()
    {
        ResolveReferences();
        WireNavigationIfNeeded();
        ApplyManagersToPanels();
        BindPanels();
        RefreshBackButtonState();
    }

    private void OnEnable()
    {
        ResolveReferences();
        WireNavigationIfNeeded();
        ApplyManagersToPanels();
        BindPanels();
        PlayerController.Spawned += OnPlayerSpawned;
        RefreshBackButtonState();
    }

    private void Start()
    {
        RefreshBackButtonState();
    }

    private void OnDisable()
    {
        PlayerController.Spawned -= OnPlayerSpawned;
        UnbindPanels();
        RestoreGameplayActionMap();
    }

    public void QueueUnlockCard(AbilityCardDefinitionSO card)
    {
        if (card == null)
            return;

        string cardId = card.CardId;
        if (string.IsNullOrEmpty(cardId) || !_queuedUnlockCardIds.Add(cardId))
            return;

        _unlockQueue.Enqueue(card);
        ShowNextUnlockCard();
    }

    public void QueueUnlockCards(IReadOnlyList<AbilityCardDefinitionSO> cards)
    {
        if (cards == null)
            return;

        for (int i = 0; i < cards.Count; i++)
            QueueUnlockCard(cards[i]);
    }

    public bool OpenPicker(
        IReadOnlyList<AbilityCardDefinitionSO> cards,
        string title = null,
        AbilityCardPickerMode mode = AbilityCardPickerMode.Custom,
        bool autoSelectFirst = true)
    {
        ResolveReferences();
        ApplyManagersToPanels();
        if (pickerPanel == null)
            return false;

        pickerPanel.Open(cards, title, mode, autoSelectFirst);
        RefreshBackButtonState();
        return true;
    }

    public void ShowIncomingAffix(CombatEntrySO incomingAffix)
    {
        ResolveReferences();
        incomingAffixController?.Show(incomingAffix);
        RefreshBackButtonState();
    }

    public void ShowIncomingAffix(AbilityCardAffixRecord incomingAffixRecord)
    {
        ResolveReferences();
        incomingAffixController?.Show(incomingAffixRecord);
        RefreshBackButtonState();
    }

    public void HideIncomingAffix()
    {
        ResolveReferences();
        incomingAffixController?.Hide();
        RefreshBackButtonState();
    }

    public bool OpenAffixBrowse(AbilityCardDefinitionSO card)
    {
        return OpenAffixCollectionBrowse(card);
    }

    public bool OpenAffixCollectionBrowse(AbilityCardDefinitionSO card)
    {
        ResolveReferences();
        ApplyManagersToPanels();
        if (affixPanel == null || card == null)
            return false;

        affixPanel.OpenBrowseCollection(card);
        RefreshBackButtonState();
        return true;
    }

    public bool OpenAffixEquippedBrowse(AbilityCardDefinitionSO card, IReadOnlyCollection<string> equippedAffixIds = null)
    {
        ResolveReferences();
        ApplyManagersToPanels();
        if (affixPanel == null || card == null)
            return false;

        List<string> resolvedEquippedAffixIds = null;
        if (equippedAffixIds == null && runtimeAffixManager != null)
        {
            resolvedEquippedAffixIds = new List<string>();
            runtimeAffixManager.GetEquippedAffixIds(card, resolvedEquippedAffixIds);
            equippedAffixIds = resolvedEquippedAffixIds;
        }

        affixPanel.OpenBrowseEquipped(card, equippedAffixIds);
        RefreshBackButtonState();
        return true;
    }

    public bool OpenAffixForIncoming(
        AbilityCardDefinitionSO card,
        CombatEntrySO incomingAffix,
        IReadOnlyCollection<string> equippedAffixIds = null)
    {
        ResolveReferences();
        ApplyManagersToPanels();
        if (affixPanel == null || card == null)
            return false;

        List<string> resolvedEquippedAffixIds = null;
        if (equippedAffixIds == null && runtimeAffixManager != null)
        {
            resolvedEquippedAffixIds = new List<string>();
            runtimeAffixManager.GetEquippedAffixIds(card, resolvedEquippedAffixIds);
            equippedAffixIds = resolvedEquippedAffixIds;
        }

        affixPanel.OpenForIncomingAffix(card, incomingAffix, equippedAffixIds);
        RefreshBackButtonState();
        return true;
    }

    public bool CloseTopmostPanel()
    {
        ResolveReferences();

        if (affixPanel != null && affixPanel.IsVisible)
        {
            affixPanel.Close();
            return true;
        }

        if (pickerPanel != null && pickerPanel.IsVisible)
        {
            pickerPanel.Close();
            return true;
        }

        if (unlockPanel != null && unlockPanel.IsVisible)
        {
            unlockPanel.Close();
            return true;
        }

        RefreshBackButtonState();
        return false;
    }

    public void GetCardsLinkedToNode(CombatSkillTreeNodeSO node, List<AbilityCardDefinitionSO> results)
    {
        ResolveReferences();
        if (results == null)
            return;

        if (collectionManager == null)
        {
            results.Clear();
            return;
        }

        collectionManager.GetCardsLinkedToNode(node, results);
    }

    public AbilityCardCollectionState GetCardState(AbilityCardDefinitionSO card)
    {
        ResolveReferences();
        if (collectionManager == null || card == null)
            return AbilityCardCollectionState.Locked;

        return collectionManager.GetCardState(card);
    }

    public bool IsCardUnlocked(AbilityCardDefinitionSO card)
    {
        ResolveReferences();
        return collectionManager != null && collectionManager.IsCardUnlocked(card);
    }

    private void ResolveReferences()
    {
        if (autoResolvePanels)
        {
            if (unlockPanel == null)
                unlockPanel = GetComponentInChildren<AbilityCardUnlockPanelController>(true);
            if (unlockPanel == null)
                unlockPanel = FindObjectOfType<AbilityCardUnlockPanelController>(true);

            if (pickerPanel == null)
                pickerPanel = GetComponentInChildren<AbilityCardPickerPanelController>(true);
            if (pickerPanel == null)
                pickerPanel = FindObjectOfType<AbilityCardPickerPanelController>(true);

            if (affixPanel == null)
                affixPanel = GetComponentInChildren<AbilityCardAffixPanelController>(true);
            if (affixPanel == null)
                affixPanel = FindObjectOfType<AbilityCardAffixPanelController>(true);

            if (incomingAffixController == null)
                incomingAffixController = GetComponentInChildren<AbilityCardIncomingAffixController>(true);
            if (incomingAffixController == null)
                incomingAffixController = FindObjectOfType<AbilityCardIncomingAffixController>(true);
        }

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

        if (runtimeAffixManager == null)
            runtimeAffixManager = GetComponentInParent<AbilityCardRuntimeAffixManager>();
        if (runtimeAffixManager == null)
            runtimeAffixManager = FindObjectOfType<AbilityCardRuntimeAffixManager>(true);

        if (playerInput == null)
            playerInput = FindObjectOfType<PlayerInput>(true);
    }

    private void ApplyManagersToPanels()
    {
        if (pickerPanel != null)
            pickerPanel.SetCollectionManager(collectionManager);
        if (affixPanel != null)
        {
            affixPanel.SetCollectionManager(collectionManager);
            affixPanel.SetRuntimeAffixManager(runtimeAffixManager);
        }
    }

    private void WireNavigationIfNeeded()
    {
        if (backButton == null)
            return;

        backButton.onClick.RemoveListener(HandleBackButtonClicked);
        backButton.onClick.AddListener(HandleBackButtonClicked);
    }

    private void BindPanels()
    {
        if (_boundUnlockPanel != unlockPanel)
        {
            if (_boundUnlockPanel != null)
                _boundUnlockPanel.Closed -= OnUnlockPanelClosed;

            _boundUnlockPanel = unlockPanel;
            if (_boundUnlockPanel != null)
                _boundUnlockPanel.Closed += OnUnlockPanelClosed;
        }

        if (_boundPickerPanel != pickerPanel)
        {
            if (_boundPickerPanel != null)
            {
                _boundPickerPanel.CardSelected -= OnPickerCardSelected;
                _boundPickerPanel.CardConfirmed -= OnPickerCardConfirmed;
                _boundPickerPanel.InspectRequested -= OnPickerInspectRequested;
                _boundPickerPanel.Closed -= OnOtherPanelClosed;
            }

            _boundPickerPanel = pickerPanel;
            if (_boundPickerPanel != null)
            {
                _boundPickerPanel.CardSelected += OnPickerCardSelected;
                _boundPickerPanel.CardConfirmed += OnPickerCardConfirmed;
                _boundPickerPanel.InspectRequested += OnPickerInspectRequested;
                _boundPickerPanel.Closed += OnOtherPanelClosed;
            }
        }

        if (_boundAffixPanel != affixPanel)
        {
            if (_boundAffixPanel != null)
                _boundAffixPanel.Closed -= OnOtherPanelClosed;

            _boundAffixPanel = affixPanel;
            if (_boundAffixPanel != null)
                _boundAffixPanel.Closed += OnOtherPanelClosed;
        }
    }

    private void UnbindPanels()
    {
        if (_boundUnlockPanel != null)
            _boundUnlockPanel.Closed -= OnUnlockPanelClosed;
        if (_boundPickerPanel != null)
        {
            _boundPickerPanel.CardSelected -= OnPickerCardSelected;
            _boundPickerPanel.CardConfirmed -= OnPickerCardConfirmed;
            _boundPickerPanel.InspectRequested -= OnPickerInspectRequested;
            _boundPickerPanel.Closed -= OnOtherPanelClosed;
        }
        if (_boundAffixPanel != null)
            _boundAffixPanel.Closed -= OnOtherPanelClosed;

        _boundUnlockPanel = null;
        _boundPickerPanel = null;
        _boundAffixPanel = null;
    }

    private void OnPlayerSpawned(PlayerController player)
    {
        if (!autoResolveManagers || player == null)
            return;

        if (collectionManager == null)
            collectionManager = player.GetComponentInChildren<AbilityCardCollectionManager>(true);
        if (loadoutManager == null)
            loadoutManager = player.GetComponentInChildren<AbilityCardLoadoutManager>(true);
        if (runtimeAffixManager == null)
            runtimeAffixManager = player.GetComponentInChildren<AbilityCardRuntimeAffixManager>(true);

        ApplyManagersToPanels();
    }

    private void HandleBackButtonClicked()
    {
        CloseTopmostPanel();
    }

    private void OnUnlockPanelClosed()
    {
        RefreshBackButtonState();
        ShowNextUnlockCard();
    }

    private void OnOtherPanelClosed()
    {
        RefreshBackButtonState();
    }

    private void ShowNextUnlockCard()
    {
        ResolveReferences();
        ApplyManagersToPanels();
        if (unlockPanel == null || unlockPanel.IsVisible)
            return;

        while (_unlockQueue.Count > 0)
        {
            AbilityCardDefinitionSO card = _unlockQueue.Dequeue();
            if (card == null)
                continue;

            _queuedUnlockCardIds.Remove(card.CardId);
            AbilityCardCollectionState state = collectionManager != null
                ? collectionManager.GetCardState(card)
                : AbilityCardCollectionState.Unlocked;
            unlockPanel.Show(card, state);
            RefreshBackButtonState();
            return;
        }

        RefreshBackButtonState();
    }

    private void OnPickerCardSelected(AbilityCardDefinitionSO card)
    {
        PickerCardSelected?.Invoke(card);
    }

    private void OnPickerCardConfirmed(AbilityCardDefinitionSO card)
    {
        PickerCardConfirmed?.Invoke(card);
    }

    private void OnPickerInspectRequested(AbilityCardDefinitionSO card)
    {
        OpenAffixCollectionBrowse(card);
    }

    private void RefreshBackButtonState()
    {
        if (backButton == null)
        {
            RefreshActionMapState();
            return;
        }

        bool shouldShow = ShouldShowBackButton();

        if (autoHideBackButtonWhenNoPanelOpen)
            backButton.gameObject.SetActive(shouldShow);
        else if (!backButton.gameObject.activeSelf)
            backButton.gameObject.SetActive(true);

        backButton.interactable = shouldShow;
        RefreshActionMapState();
    }

    private bool ShouldShowBackButton()
    {
        return (unlockPanel != null && unlockPanel.IsVisible) ||
               (pickerPanel != null && pickerPanel.IsVisible) ||
               (affixPanel != null && affixPanel.IsVisible);
    }

    private bool ShouldUseUiActionMap()
    {
        return ShouldShowBackButton() ||
               (incomingAffixController != null && incomingAffixController.IsVisible);
    }

    private void RefreshActionMapState()
    {
        if (!switchToUiActionMapWhenPanelsOpen)
            return;

        ResolveReferences();
        if (playerInput == null || playerInput.actions == null)
            return;

        if (ShouldUseUiActionMap())
            SwitchToUiActionMap();
        else
            RestoreGameplayActionMap();
    }

    private void SwitchToUiActionMap()
    {
        if (playerInput == null || playerInput.actions == null)
            return;

        InputActionMap currentMap = playerInput.currentActionMap;
        if (currentMap != null && string.Equals(currentMap.name, uiActionMapName, StringComparison.Ordinal))
            return;

        _cachedActionMapName = currentMap != null && !string.IsNullOrWhiteSpace(currentMap.name)
            ? currentMap.name
            : gameplayActionMapName;

        if (string.IsNullOrWhiteSpace(uiActionMapName))
            return;

        InputActionMap uiMap = playerInput.actions.FindActionMap(uiActionMapName, throwIfNotFound: false);
        if (uiMap == null)
            return;

        playerInput.SwitchCurrentActionMap(uiActionMapName);
        _switchedActionMapByController = true;
    }

    private void RestoreGameplayActionMap()
    {
        if (!_switchedActionMapByController || playerInput == null || playerInput.actions == null)
            return;

        string targetMapName = !string.IsNullOrWhiteSpace(_cachedActionMapName)
            ? _cachedActionMapName
            : gameplayActionMapName;

        _cachedActionMapName = string.Empty;
        _switchedActionMapByController = false;

        if (string.IsNullOrWhiteSpace(targetMapName))
            return;

        InputActionMap targetMap = playerInput.actions.FindActionMap(targetMapName, throwIfNotFound: false);
        if (targetMap == null)
            return;

        InputActionMap currentMap = playerInput.currentActionMap;
        if (currentMap != null && string.Equals(currentMap.name, targetMapName, StringComparison.Ordinal))
            return;

        playerInput.SwitchCurrentActionMap(targetMapName);
    }
}
