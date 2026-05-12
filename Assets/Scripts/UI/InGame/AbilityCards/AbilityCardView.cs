using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class AbilityCardView : MonoBehaviour, IPointerClickHandler
{
    [Header("References")]
    [SerializeField] private Button flipButton;
    [SerializeField] private Button inspectButton;
    [SerializeField] private TMP_Text nameLabel;
    [SerializeField] private Image iconImage;
    [SerializeField] private Image cardImage;
    [SerializeField] private Image backImage;
    [SerializeField] private GameObject revealRoot;
    [SerializeField] private Animator revealAnimator;
    [SerializeField] private GameObject frontRoot;
    [SerializeField] private GameObject backRoot;
    [SerializeField] private GameObject lockedRoot;
    [SerializeField] private GameObject selectedRoot;

    [Header("Initialization")]
    [SerializeField] private AbilityCardViewInitializationMode defaultInitializationMode = AbilityCardViewInitializationMode.Default;

    [Header("Reveal")]
    [SerializeField, Min(0f)] private float fallbackRevealDuration = 0.3f;

    [Header("Debug")]
    [SerializeField] private bool enableClickRevealTest;
    [SerializeField] private bool showBackOnEnableForRevealTest = true;

    public event Action<AbilityCardView> Clicked;
    public event Action<AbilityCardView> InspectRequested;
    public event Action<AbilityCardView> RevealCompleted;

    public AbilityCardDefinitionSO Card { get; private set; }
    public AbilityCardCollectionState CollectionState { get; private set; }
    public AbilityCardRevealMode RevealMode { get; private set; }
    public AbilityCardViewInitializationMode InitializationMode { get; private set; }

    private Coroutine _revealRoutine;
    private bool _revealed = true;
    private bool _baseInteractable = true;
    private string _defaultNameLabelText = string.Empty;

    private void Awake()
    {
        if (nameLabel != null)
            _defaultNameLabelText = nameLabel.text;

        if (flipButton != null)
            flipButton.onClick.AddListener(HandleFlipClicked);
        if (inspectButton != null)
            inspectButton.onClick.AddListener(HandleInspectClicked);
    }

    private void OnEnable()
    {
        if (!Application.isPlaying || !enableClickRevealTest || !showBackOnEnableForRevealTest)
            return;

        ShowBackForRevealTest();
    }

    private void OnDestroy()
    {
        if (flipButton != null)
            flipButton.onClick.RemoveListener(HandleFlipClicked);
        if (inspectButton != null)
            inspectButton.onClick.RemoveListener(HandleInspectClicked);
    }

    public void SetCard(
        AbilityCardDefinitionSO card,
        AbilityCardCollectionState state,
        bool selected = false,
        bool interactable = true,
        string placeholderText = "",
        AbilityCardRevealMode revealMode = AbilityCardRevealMode.None,
        AbilityCardViewInitializationMode? initializationMode = null)
    {
        StopRevealRoutine();

        Card = card;
        CollectionState = state;
        InitializationMode = initializationMode ?? defaultInitializationMode;
        RevealMode = InitializationMode == AbilityCardViewInitializationMode.FrontOnly
            ? AbilityCardRevealMode.None
            : revealMode;
        _revealed = true;
        _baseInteractable = interactable && (card != null || !string.IsNullOrWhiteSpace(placeholderText));

        if (selectedRoot != null)
            selectedRoot.SetActive(selected);

        if (card == null)
        {
            if (nameLabel != null)
                nameLabel.text = placeholderText ?? string.Empty;
            if (iconImage != null)
            {
                iconImage.sprite = null;
                iconImage.enabled = false;
            }
            if (cardImage != null)
            {
                cardImage.sprite = null;
                cardImage.enabled = false;
            }
            if (backImage != null)
            {
                backImage.sprite = null;
                backImage.enabled = false;
            }

            SetFrontVisible(false);
            SetBackVisible(false);
            SetRevealVisible(false);
            if (lockedRoot != null)
                lockedRoot.SetActive(false);
            ApplyAnimatorController(null);
            RefreshInteractionState();
            return;
        }

        if (nameLabel != null)
            nameLabel.text = state == AbilityCardCollectionState.Locked ? _defaultNameLabelText : card.DisplayName;

        if (iconImage != null)
        {
            iconImage.sprite = card.icon;
            iconImage.enabled = state != AbilityCardCollectionState.Locked && card.icon != null;
        }

        if (cardImage != null)
        {
            cardImage.sprite = card.cardSprite;
            cardImage.enabled = state != AbilityCardCollectionState.Locked && card.cardSprite != null;
        }
        if (backImage != null)
        {
            backImage.sprite = card.backSprite;
            backImage.enabled = state != AbilityCardCollectionState.Locked && card.backSprite != null;
        }
        bool showFront = state != AbilityCardCollectionState.Locked;
        SetFrontVisible(showFront);
        SetBackVisible(false);
        SetRevealVisible(false);
        if (lockedRoot != null)
            lockedRoot.SetActive(state == AbilityCardCollectionState.Locked);

        ApplyAnimatorController(card.revealAnimatorController);

        if (showFront && revealMode == AbilityCardRevealMode.PlayOnBind)
        {
            _revealed = false;
            SetFrontVisible(false);
            SetBackVisible(false);
            PlayReveal();
        }
        else if (showFront && revealMode == AbilityCardRevealMode.WaitForClick)
        {
            _revealed = false;
            SetFrontVisible(false);
            SetBackVisible(true);
            SetRevealVisible(false);
        }

        RefreshInteractionState();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData != null && eventData.button != PointerEventData.InputButton.Left)
            return;

        HandleClicked();
    }

    public void PlayReveal()
    {
        if (!enableClickRevealTest && (Card == null || CollectionState == AbilityCardCollectionState.Locked))
            return;

        StopRevealRoutine();
        _revealRoutine = StartCoroutine(PlayRevealRoutine());
    }

    private IEnumerator PlayRevealRoutine()
    {
        SetFrontVisible(false);
        SetBackVisible(false);
        SetRevealVisible(true);
        RefreshInteractionState();
        if (Card != null)
            ApplyAnimatorController(Card.revealAnimatorController);

        if (revealAnimator != null)
        {
            revealAnimator.Rebind();
            revealAnimator.Update(0f);
        }

        yield return new WaitForSecondsRealtime(fallbackRevealDuration);

        SetFrontVisible(true);
        SetBackVisible(false);
        SetRevealVisible(false);
        _revealed = true;
        _revealRoutine = null;
        RefreshInteractionState();
        RevealCompleted?.Invoke(this);
    }

    private void HandleClicked()
    {
        if (!CanHandleMainClick())
            return;

        if (enableClickRevealTest)
        {
            if (IsRevealVisible())
                return;

            if (IsBackVisible())
            {
                PlayReveal();
                return;
            }

            ShowBackForRevealTest();
            return;
        }

        if (RevealMode == AbilityCardRevealMode.WaitForClick && !_revealed)
        {
            PlayReveal();
            return;
        }

        Clicked?.Invoke(this);
    }

    private void HandleFlipClicked()
    {
        if (IsRevealVisible())
            return;

        if (IsBackVisible())
            PlayReveal();
    }

    private void HandleInspectClicked()
    {
        if (Card == null || CollectionState == AbilityCardCollectionState.Locked)
            return;

        InspectRequested?.Invoke(this);
    }

    private void StopRevealRoutine()
    {
        if (_revealRoutine != null)
            StopCoroutine(_revealRoutine);
        _revealRoutine = null;
    }

    private void ShowBackForRevealTest()
    {
        StopRevealRoutine();
        _revealed = false;
        SetFrontVisible(false);
        SetBackVisible(true);
        SetRevealVisible(false);
        RefreshInteractionState();
    }

    private void SetFrontVisible(bool visible)
    {
        if (frontRoot != null)
            frontRoot.SetActive(visible);
        else
        {
            bool canShowFrontGraphic = visible &&
                                       Card != null &&
                                       CollectionState != AbilityCardCollectionState.Locked;

            if (iconImage != null)
                iconImage.enabled = canShowFrontGraphic && iconImage.sprite != null;
            if (cardImage != null)
                cardImage.enabled = canShowFrontGraphic && cardImage.sprite != null;
        }
    }

    private void SetBackVisible(bool visible)
    {
        if (backRoot != null)
            backRoot.SetActive(visible);
        else if (backImage != null)
        {
            bool canShowBackGraphic = visible &&
                                      Card != null &&
                                      CollectionState != AbilityCardCollectionState.Locked;
            backImage.enabled = canShowBackGraphic && backImage.sprite != null;
        }
    }

    private void SetRevealVisible(bool visible)
    {
        if (revealRoot != null)
            revealRoot.SetActive(visible);
    }

    private void RefreshInteractionState()
    {
        bool canInspect = Card != null &&
                          CollectionState != AbilityCardCollectionState.Locked &&
                          !IsBackVisible() &&
                          !IsRevealVisible();
        if (inspectButton != null)
        {
            inspectButton.gameObject.SetActive(canInspect);
            inspectButton.interactable = canInspect;
        }

        bool canFlip = Card != null &&
                       CollectionState != AbilityCardCollectionState.Locked &&
                       IsBackVisible() &&
                       !IsRevealVisible();
        if (flipButton != null)
        {
            flipButton.gameObject.SetActive(canFlip);
            flipButton.interactable = canFlip;
        }
    }

    private bool IsBackVisible()
    {
        if (backRoot != null)
            return backRoot.activeSelf;

        return backImage != null && backImage.enabled;
    }

    private bool IsRevealVisible()
    {
        return revealRoot != null && revealRoot.activeSelf;
    }

    private void ApplyAnimatorController(RuntimeAnimatorController controller)
    {
        if (revealAnimator == null)
            return;

        if (revealAnimator.runtimeAnimatorController == controller)
            return;

        revealAnimator.runtimeAnimatorController = controller;
    }

    private bool CanHandleMainClick()
    {
        return _baseInteractable && !IsBackVisible() && !IsRevealVisible();
    }
}
