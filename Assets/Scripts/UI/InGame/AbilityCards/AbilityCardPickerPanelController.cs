using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class AbilityCardPickerPanelController : MonoBehaviour
{
    [SerializeField] private GameObject panelRoot;
    [SerializeField] private AbilityCardCollectionManager collectionManager;
    [SerializeField] private bool autoResolveCollectionManager = true;

    [Header("Cards")]
    [SerializeField] private RectTransform cardsRoot;
    [SerializeField] private GameObject slotPrefabObject;
    [SerializeField] private ScrollRect scrollRect;

    [Header("Input")]
    [SerializeField] private PlayerInput playerInput;
    [SerializeField] private bool autoResolvePlayerInput = true;
    [SerializeField] private InputActionReference mouseWheelAction;
    [SerializeField] private string mouseWheelActionName = "MouseWheel";
    [SerializeField, Min(0f)] private float wheelHorizontalScrollScale = 0.0025f;
    [SerializeField] private bool hideOnStart = true;

    private readonly List<AbilityCardDefinitionSO> _cards = new();
    private readonly List<AbilityCardSlotView> _slotViews = new();
    private AbilityCardDefinitionSO _selectedCard;
    private bool _mouseWheelEnabledByPanel;
    private int _lastAppliedWheelFrame = -1;
    private InputAction _boundMouseWheelAction;

    public bool IsVisible => panelRoot != null && panelRoot.activeSelf;
    public event Action<AbilityCardDefinitionSO> CardSelected;
    public event Action<AbilityCardDefinitionSO> CardConfirmed;
    public event Action<AbilityCardDefinitionSO> InspectRequested;
    public event Action Closed;

    private void Awake()
    {
        if (hideOnStart)
            SetPanelVisible(false);
    }

    private void Start()
    {
        ResolveCollectionManager();
        ResolvePlayerInput();
    }

    private void OnEnable()
    {
        ResolvePlayerInput();
        BindMouseWheelAction();
    }

    private void OnDisable()
    {
        UnbindMouseWheelAction();
    }

    private void Update()
    {
        if (!IsVisible || scrollRect == null || Mouse.current == null)
            return;

        if (_lastAppliedWheelFrame == Time.frameCount)
            return;

        Vector2 directScroll = Mouse.current.scroll.ReadValue();
        float delta = Mathf.Abs(directScroll.y) > Mathf.Abs(directScroll.x) ? directScroll.y : directScroll.x;
        if (Mathf.Approximately(delta, 0f))
            return;

        ApplyWheelDelta(delta);
    }

    public void SetCollectionManager(AbilityCardCollectionManager value)
    {
        collectionManager = value;
        if (panelRoot != null && panelRoot.activeInHierarchy)
            RefreshAll();
    }

    public void Open(
        IReadOnlyList<AbilityCardDefinitionSO> cards,
        string title = null,
        AbilityCardPickerMode mode = AbilityCardPickerMode.Custom,
        bool autoSelectFirst = true)
    {
        ResolveCollectionManager();
        ResolvePlayerInput();
        _cards.Clear();

        if (cards != null)
        {
            for (int i = 0; i < cards.Count; i++)
            {
                AbilityCardDefinitionSO card = cards[i];
                if (card != null)
                    _cards.Add(card);
            }
        }

        _selectedCard = autoSelectFirst && _cards.Count > 0 ? _cards[0] : null;
        SetPanelVisible(true);
        ResetScrollPosition();
        RefreshAll();
    }

    public void Close()
    {
        SetPanelVisible(false);
        Closed?.Invoke();
    }

    public AbilityCardDefinitionSO GetSelectedCard()
    {
        return _selectedCard;
    }

    private void RefreshAll()
    {
        RefreshCards();
    }

    private void RefreshCards()
    {
        if (cardsRoot == null || slotPrefabObject == null)
            return;

        EnsureSlotCount(_cards.Count);

        for (int i = 0; i < _slotViews.Count; i++)
        {
            AbilityCardSlotView slotView = _slotViews[i];
            bool visible = i < _cards.Count;
            slotView.gameObject.SetActive(visible);
            if (!visible)
            {
                slotView.Clear();
                continue;
            }

            AbilityCardDefinitionSO card = _cards[i];
            AbilityCardCollectionState state = collectionManager != null
                ? collectionManager.GetCardState(card)
                : AbilityCardCollectionState.Unlocked;

            slotView.SetCard(
                card,
                state,
                visible: true,
                selected: card == _selectedCard,
                interactable: true,
                slotName: card.DisplayName,
                revealMode: AbilityCardRevealMode.None,
                initializationMode: AbilityCardViewInitializationMode.FrontOnly);
        }
    }

    private void EnsureSlotCount(int count)
    {
        if (!CanInstantiateIntoRoot(cardsRoot, nameof(AbilityCardPickerPanelController)))
            return;

        while (_slotViews.Count < count)
        {
            GameObject slotObject = Instantiate(slotPrefabObject, cardsRoot);
            AbilityCardSlotView slotView = slotObject.GetComponent<AbilityCardSlotView>();
            if (slotView == null)
                slotView = slotObject.GetComponentInChildren<AbilityCardSlotView>(true);
            if (slotView == null)
                slotView = slotObject.AddComponent<AbilityCardSlotView>();

            AbilityCardView cardView = slotView.CardView;
            if (cardView != null)
            {
                cardView.Clicked += OnCardClicked;
                cardView.InspectRequested += OnInspectRequested;
            }

            Button selectButton = slotView.SelectButton;
            if (selectButton != null)
                selectButton.onClick.AddListener(() => OnSlotButtonClicked(slotView));

            _slotViews.Add(slotView);
        }
    }

    private static bool CanInstantiateIntoRoot(RectTransform root, string ownerName)
    {
        if (root == null)
            return false;

        if (root.gameObject.scene.IsValid())
            return true;

        Debug.LogWarning(
            $"[AbilityCards] {ownerName} slot root '{root.name}' is not a scene instance. " +
            "Please assign the runtime panel child from Hierarchy, not a prefab asset child from Project.");
        return false;
    }

    private void OnCardClicked(AbilityCardView view)
    {
        if (view == null || view.Card == null)
            return;

        _selectedCard = view.Card;
        RefreshAll();
        CardSelected?.Invoke(_selectedCard);
    }

    private void OnSlotButtonClicked(AbilityCardSlotView slotView)
    {
        AbilityCardDefinitionSO card = slotView != null && slotView.CardView != null
            ? slotView.CardView.Card
            : null;
        if (card == null)
            return;

        _selectedCard = card;
        RefreshAll();
        CardSelected?.Invoke(card);
        CardConfirmed?.Invoke(card);
    }

    private void OnInspectRequested(AbilityCardView view)
    {
        if (view == null || view.Card == null)
            return;

        InspectRequested?.Invoke(view.Card);
    }

    private void BindMouseWheelAction()
    {
        UnbindMouseWheelAction();

        InputAction action = ResolveMouseWheelAction();
        _mouseWheelEnabledByPanel = false;
        if (action == null)
            return;

        action.performed -= OnMouseWheelPerformed;
        action.performed += OnMouseWheelPerformed;
        _boundMouseWheelAction = action;
        if (!action.enabled)
        {
            action.Enable();
            _mouseWheelEnabledByPanel = true;
        }
    }

    private void UnbindMouseWheelAction()
    {
        InputAction action = _boundMouseWheelAction;
        if (action == null)
            return;

        action.performed -= OnMouseWheelPerformed;
        if (_mouseWheelEnabledByPanel && action.enabled)
            action.Disable();
        _mouseWheelEnabledByPanel = false;
        _boundMouseWheelAction = null;
    }

    private void OnMouseWheelPerformed(InputAction.CallbackContext context)
    {
        if (!IsVisible || scrollRect == null)
            return;

        Vector2 scrollValue = context.ReadValue<Vector2>();
        float delta = Mathf.Abs(scrollValue.y) > Mathf.Abs(scrollValue.x) ? scrollValue.y : scrollValue.x;
        if (Mathf.Approximately(delta, 0f))
            return;

        ApplyWheelDelta(delta);
    }

    private void ResolveCollectionManager()
    {
        if (collectionManager != null || !autoResolveCollectionManager)
            return;

        collectionManager = GetComponentInParent<AbilityCardCollectionManager>();
        if (collectionManager == null)
            collectionManager = FindObjectOfType<AbilityCardCollectionManager>(true);
    }

    private void ResolvePlayerInput()
    {
        if (playerInput != null || !autoResolvePlayerInput)
            return;

        playerInput = FindObjectOfType<PlayerInput>(true);
    }

    private void SetPanelVisible(bool visible)
    {
        if (panelRoot != null)
        {
            panelRoot.SetActive(visible);
            return;
        }

        if (Application.isPlaying)
            Debug.LogWarning("[AbilityCards] AbilityCardPickerPanelController.panelRoot is not assigned.", this);
    }

    private void ResetScrollPosition()
    {
        if (scrollRect != null)
            scrollRect.horizontalNormalizedPosition = 0f;
    }

    private void ApplyWheelDelta(float delta)
    {
        if (scrollRect == null)
            return;

        float next = scrollRect.horizontalNormalizedPosition - delta * wheelHorizontalScrollScale;
        scrollRect.horizontalNormalizedPosition = Mathf.Clamp01(next);
        _lastAppliedWheelFrame = Time.frameCount;
    }

    private InputAction ResolveMouseWheelAction()
    {
        if (mouseWheelAction != null && mouseWheelAction.action != null)
            return mouseWheelAction.action;

        if (playerInput == null || playerInput.actions == null)
            return null;

        InputActionMap currentMap = playerInput.currentActionMap;
        if (currentMap != null)
        {
            InputAction currentMapAction = currentMap.FindAction(mouseWheelActionName, throwIfNotFound: false);
            if (currentMapAction != null)
                return currentMapAction;
        }

        InputAction namedAction = playerInput.actions.FindAction(mouseWheelActionName, throwIfNotFound: false);
        if (namedAction != null)
            return namedAction;

        return playerInput.actions.FindAction("UI/" + mouseWheelActionName, throwIfNotFound: false);
    }
}
