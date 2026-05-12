using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class AbilityCardRunAffixPickupFlowController : MonoBehaviour
{
    private enum PickupFlowStage
    {
        None = 0,
        PickingCard = 1,
        ResolvingAffix = 2
    }

    [SerializeField] private AbilityCardUiController uiController;
    [SerializeField] private AbilityCardCollectionManager collectionManager;
    [SerializeField] private AbilityCardLoadoutManager loadoutManager;
    [SerializeField] private AbilityCardRuntimeAffixManager runtimeAffixManager;
    [SerializeField] private bool autoResolveReferences = true;

    private readonly List<AbilityCardDefinitionSO> _candidateCards = new();
    private readonly List<string> _equippedAffixIdsBuffer = new();
    private PickupFlowStage _stage;
    private WorldAbilityAffixPickup _activePickup;
    private CombatEntrySO _activeIncomingAffix;
    private bool _ignorePickerClosedOnce;
    private bool _applyingPickup;
    private AbilityCardUiController _boundUiController;
    private AbilityCardAffixPanelController _boundAffixPanel;
    private AbilityCardPickerPanelController _boundPickerPanel;

    private void Awake()
    {
        ResolveReferences();
        BindUiController();
    }

    private void OnEnable()
    {
        ResolveReferences();
        BindUiController();
        PlayerController.Spawned += OnPlayerSpawned;
    }

    private void OnDisable()
    {
        PlayerController.Spawned -= OnPlayerSpawned;
        UnbindUiController();
        ResetFlow();
    }

    public bool IsFlowActive => _stage != PickupFlowStage.None;

    public bool TryBeginPickup(WorldAbilityAffixPickup pickup, PlayerInteractor interactor)
    {
        ResolveReferences();
        BindUiController();

        if (IsFlowActive || pickup == null || pickup.AffixEntry == null || uiController == null || loadoutManager == null || runtimeAffixManager == null)
            return false;

        BuildCandidateCards(pickup.AffixEntry, _candidateCards);
        if (_candidateCards.Count == 0)
            return false;

        _activePickup = pickup;
        _activeIncomingAffix = pickup.AffixEntry;
        _stage = PickupFlowStage.PickingCard;

        if (interactor != null)
            interactor.FaceTowards(pickup.transform.position);

        uiController.ShowIncomingAffix(_activeIncomingAffix);

        bool opened = uiController.OpenPicker(
            _candidateCards,
            mode: AbilityCardPickerMode.AffixTarget,
            autoSelectFirst: true);

        if (!opened)
            ResetFlow();

        return opened;
    }

    private void OnPlayerSpawned(PlayerController player)
    {
        if (!autoResolveReferences || player == null)
            return;

        if (collectionManager == null)
            collectionManager = player.GetComponentInChildren<AbilityCardCollectionManager>(true);
        if (loadoutManager == null)
            loadoutManager = player.GetComponentInChildren<AbilityCardLoadoutManager>(true);
        if (runtimeAffixManager == null)
            runtimeAffixManager = player.GetComponentInChildren<AbilityCardRuntimeAffixManager>(true);
    }

    private void ResolveReferences()
    {
        if (!autoResolveReferences)
            return;

        if (uiController == null)
            uiController = FindObjectOfType<AbilityCardUiController>(true);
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

    private void BindUiController()
    {
        if (_boundUiController != uiController)
        {
            if (_boundUiController != null)
                _boundUiController.PickerCardConfirmed -= OnPickerCardConfirmed;

            _boundUiController = uiController;
            if (_boundUiController != null)
                _boundUiController.PickerCardConfirmed += OnPickerCardConfirmed;
        }

        AbilityCardPickerPanelController pickerPanel = uiController != null ? uiController.PickerPanel : null;
        if (_boundPickerPanel != pickerPanel)
        {
            if (_boundPickerPanel != null)
                _boundPickerPanel.Closed -= OnPickerClosed;

            _boundPickerPanel = pickerPanel;
            if (_boundPickerPanel != null)
                _boundPickerPanel.Closed += OnPickerClosed;
        }

        AbilityCardAffixPanelController affixPanel = uiController != null ? uiController.AffixPanel : null;
        if (_boundAffixPanel != affixPanel)
        {
            if (_boundAffixPanel != null)
            {
                _boundAffixPanel.AddConfirmed -= OnAffixAddConfirmed;
                _boundAffixPanel.ReplaceConfirmed -= OnAffixReplaceConfirmed;
                _boundAffixPanel.Closed -= OnAffixPanelClosed;
            }

            _boundAffixPanel = affixPanel;
            if (_boundAffixPanel != null)
            {
                _boundAffixPanel.AddConfirmed += OnAffixAddConfirmed;
                _boundAffixPanel.ReplaceConfirmed += OnAffixReplaceConfirmed;
                _boundAffixPanel.Closed += OnAffixPanelClosed;
            }
        }
    }

    private void UnbindUiController()
    {
        if (_boundUiController != null)
            _boundUiController.PickerCardConfirmed -= OnPickerCardConfirmed;
        if (_boundPickerPanel != null)
            _boundPickerPanel.Closed -= OnPickerClosed;
        if (_boundAffixPanel != null)
        {
            _boundAffixPanel.AddConfirmed -= OnAffixAddConfirmed;
            _boundAffixPanel.ReplaceConfirmed -= OnAffixReplaceConfirmed;
            _boundAffixPanel.Closed -= OnAffixPanelClosed;
        }

        _boundUiController = null;
        _boundPickerPanel = null;
        _boundAffixPanel = null;
    }

    private void BuildCandidateCards(CombatEntrySO incomingAffix, List<AbilityCardDefinitionSO> results)
    {
        results.Clear();
        if (loadoutManager == null || runtimeAffixManager == null || incomingAffix == null)
            return;

        loadoutManager.CollectEquippedCards(results, includeDerives: true);
        for (int i = results.Count - 1; i >= 0; i--)
        {
            if (!runtimeAffixManager.CanCardAcceptAffix(results[i], incomingAffix))
                results.RemoveAt(i);
        }
    }

    private void OnPickerCardConfirmed(AbilityCardDefinitionSO card)
    {
        if (_stage != PickupFlowStage.PickingCard || _activeIncomingAffix == null || card == null || !_candidateCards.Contains(card))
            return;

        _stage = PickupFlowStage.ResolvingAffix;
        runtimeAffixManager.GetEquippedAffixIds(card, _equippedAffixIdsBuffer);
        AbilityCardAffixRecord contextualIncomingRecord =
            AbilityCardEntryCollector.CreateContextualRecord(
                card,
                collectionManager,
                _activeIncomingAffix,
                _equippedAffixIdsBuffer,
                discovered: true,
                equipped: false);
        uiController.ShowIncomingAffix(contextualIncomingRecord);

        _ignorePickerClosedOnce = true;
        uiController.PickerPanel?.Close();
        _ignorePickerClosedOnce = false;

        uiController.OpenAffixForIncoming(card, _activeIncomingAffix, _equippedAffixIdsBuffer);
    }

    private void OnPickerClosed()
    {
        if (_ignorePickerClosedOnce)
            return;

        if (_stage == PickupFlowStage.PickingCard && !_applyingPickup)
            ResetFlow();
    }

    private void OnAffixPanelClosed()
    {
        if (_stage == PickupFlowStage.ResolvingAffix && !_applyingPickup)
            ResetFlow();
    }

    private void OnAffixAddConfirmed(AbilityCardDefinitionSO card, CombatEntrySO incomingAffix)
    {
        if (_stage != PickupFlowStage.ResolvingAffix || _activeIncomingAffix == null || card == null || incomingAffix == null)
            return;

        if (!ReferenceEquals(incomingAffix, _activeIncomingAffix))
            return;

        if (!runtimeAffixManager.TryApplyAffix(card, incomingAffix))
            return;

        if (collectionManager != null)
            collectionManager.MarkAffixDiscovered(card, incomingAffix);

        CompletePickup();
    }

    private void OnAffixReplaceConfirmed(AbilityCardDefinitionSO card, CombatEntrySO replacedAffix, CombatEntrySO incomingAffix, int _)
    {
        if (_stage != PickupFlowStage.ResolvingAffix || _activeIncomingAffix == null || card == null || incomingAffix == null)
            return;

        if (!ReferenceEquals(incomingAffix, _activeIncomingAffix))
            return;

        string replacedAffixId = replacedAffix != null
            ? (!string.IsNullOrWhiteSpace(replacedAffix.entryId) ? replacedAffix.entryId : replacedAffix.name)
            : null;

        if (!runtimeAffixManager.TryApplyAffix(card, incomingAffix, replacedAffixId))
            return;

        if (collectionManager != null)
            collectionManager.MarkAffixDiscovered(card, incomingAffix);

        CompletePickup();
    }

    private void CompletePickup()
    {
        _applyingPickup = true;
        try
        {
            _activePickup?.Consume();
            if (uiController != null)
            {
                AbilityCardAffixPanelController panel = uiController.AffixPanel;
                if (panel != null)
                    panel.Close();
            }
        }
        finally
        {
            _applyingPickup = false;
            ResetFlow();
        }
    }

    private void ResetFlow()
    {
        if (uiController != null)
            uiController.HideIncomingAffix();
        _candidateCards.Clear();
        _equippedAffixIdsBuffer.Clear();
        _activePickup = null;
        _activeIncomingAffix = null;
        _stage = PickupFlowStage.None;
        _ignorePickerClosedOnce = false;
        _applyingPickup = false;
    }
}
