using System;
using System.Collections;
using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class AbilityCardUnlockPanelController : MonoBehaviour
{
    [SerializeField] private GameObject panelRoot;
    [SerializeField] private AbilityCardView cardView;
    [SerializeField] private TMP_Text cardNameText;
    [SerializeField] private bool hideOnStart = true;
    [SerializeField] private bool autoCloseAfterReveal = true;
    [SerializeField, Min(0f)] private float autoCloseDelay = 0.8f;

    public event Action Closed;

    public bool IsVisible => panelRoot != null && panelRoot.activeSelf;
    public AbilityCardDefinitionSO CurrentCard { get; private set; }

    private Coroutine _autoCloseRoutine;

    private void Awake()
    {
        if (cardView != null)
            cardView.RevealCompleted += OnCardRevealCompleted;

        if (hideOnStart)
            SetPanelVisible(false);
    }

    private void OnDestroy()
    {
        if (cardView != null)
            cardView.RevealCompleted -= OnCardRevealCompleted;
    }

    public void Show(AbilityCardDefinitionSO card, AbilityCardCollectionState state = AbilityCardCollectionState.Unlocked)
    {
        StopAutoCloseRoutine();
        CurrentCard = card;
        SetPanelVisible(true);

        if (cardView != null)
            cardView.SetCard(card, state, interactable: true, revealMode: AbilityCardRevealMode.WaitForClick);

        if (cardNameText != null)
            cardNameText.text = card != null ? card.DisplayName : string.Empty;
    }

    public void Close()
    {
        StopAutoCloseRoutine();
        CurrentCard = null;
        SetPanelVisible(false);
        Closed?.Invoke();
    }

    private void OnCardRevealCompleted(AbilityCardView view)
    {
        if (!autoCloseAfterReveal || view == null || view.Card == null || view.Card != CurrentCard || !IsVisible)
            return;

        StopAutoCloseRoutine();
        _autoCloseRoutine = StartCoroutine(AutoCloseAfterDelay());
    }

    private IEnumerator AutoCloseAfterDelay()
    {
        if (autoCloseDelay > 0f)
            yield return new WaitForSecondsRealtime(autoCloseDelay);

        _autoCloseRoutine = null;
        if (IsVisible)
            Close();
    }

    private void StopAutoCloseRoutine()
    {
        if (_autoCloseRoutine == null)
            return;

        StopCoroutine(_autoCloseRoutine);
        _autoCloseRoutine = null;
    }

    private void SetPanelVisible(bool visible)
    {
        if (panelRoot != null)
        {
            panelRoot.SetActive(visible);
            return;
        }

        if (Application.isPlaying)
            Debug.LogWarning("[AbilityCards] AbilityCardUnlockPanelController.panelRoot is not assigned.", this);
    }
}
