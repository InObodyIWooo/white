using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class InGameAbilityCardCollectionPageController : MonoBehaviour
{
    [SerializeField] private AbilityCardCollectionManager collectionManager;
    [SerializeField] private bool autoResolveCollectionManager = true;

    [Header("Card Grid")]
    [SerializeField] private RectTransform cardsRoot;
    [SerializeField] private GameObject slotPrefabObject;
    [SerializeField, Min(1)] private int slotsPerPage = 8;
    [SerializeField] private bool showLockedCards;

    [Header("Paging")]
    [SerializeField] private Button previousPageButton;
    [SerializeField] private Button nextPageButton;
    [SerializeField] private TMP_Text pageLabelText;
    [SerializeField] private string pageLabelFormat = "Page {0}/{1}";

    [Header("Page Flip")]
    [SerializeField] private GameObject pageFlipRoot;
    [SerializeField] private Animator pageFlipAnimator;
    [SerializeField, Min(0f)] private float pageFlipDuration = 0.35f;
    [SerializeField, Range(0f, 1f)] private float switchPageAtNormalizedTime = 0.5f;
    [SerializeField] private bool hidePageFlipWhenIdle = true;
    [SerializeField] private bool useUnscaledTimeForFlip = true;

    [Header("Detail")]
    [SerializeField] private TMP_Text detailNameText;
    [SerializeField] private TMP_Text detailDescriptionText;
    [SerializeField] private TMP_Text detailStateText;
    [SerializeField] private RectTransform deriveCardsRoot;
    [SerializeField] private AbilityCardView deriveCardViewPrefab;
    [SerializeField] private AbilityCardUiController uiController;
    [SerializeField] private bool autoResolveUiController = true;
    [SerializeField] private TMP_Text statusText;

    private readonly List<AbilityCardSlotView> _slotViews = new();
    private readonly List<AbilityCardView> _deriveViews = new();
    private AbilityCardCollectionManager _boundCollectionManager;
    private AbilityCardDefinitionSO _selectedCard;
    private bool _uiWired;
    private int _currentPageIndex;
    private bool _isSwitchingPage;
    private bool _hasQueuedPage;
    private int _queuedPageIndex = -1;
    private Coroutine _pageFlipRoutine;

    private void OnEnable()
    {
        ResolveCollectionManager();
        ResolveUiController();
        EnsureSlotViews();
        WireUiIfNeeded();
        BindCollectionManager(collectionManager);
        PlayerController.Spawned += OnPlayerSpawned;
        GameLocalizationService.Instance.LanguageChanged += OnLanguageChanged;

        if (hidePageFlipWhenIdle)
            SetPageFlipVisible(false);

        RefreshAll();
    }

    private void OnDisable()
    {
        PlayerController.Spawned -= OnPlayerSpawned;
        BindCollectionManager(null);
        StopPageFlipTransition();
        if (GameLocalizationService.HasInstance)
            GameLocalizationService.Instance.LanguageChanged -= OnLanguageChanged;
    }

    public void PreviousPage()
    {
        RequestPage(_currentPageIndex - 1, animate: true);
    }

    public void NextPage()
    {
        RequestPage(_currentPageIndex + 1, animate: true);
    }

    private void RefreshAll()
    {
        EnsureSlotViews();
        ClampPageIndex();
        RefreshCardGrid();
        RefreshPaging();
        RefreshDetailPanel();
    }

    private void RefreshCardGrid()
    {
        if (_slotViews.Count == 0)
            return;

        IReadOnlyList<AbilityCardDefinitionSO> catalogCards = GetCatalogCards();
        int pageStart = _currentPageIndex * GetSlotCapacity();
        int pageEndExclusive = Mathf.Min(pageStart + GetSlotCapacity(), _slotViews.Count);
        AbilityCardDefinitionSO selectedCardForPage = ResolveSelectedCardForCurrentPage(catalogCards, pageStart, pageEndExclusive);
        _selectedCard = selectedCardForPage;

        for (int i = 0; i < _slotViews.Count; i++)
        {
            AbilityCardSlotView slotView = _slotViews[i];
            if (slotView == null)
                continue;

            bool belongsToCurrentPage = i >= pageStart && i < pageEndExclusive;
            slotView.gameObject.SetActive(belongsToCurrentPage);
            if (!belongsToCurrentPage)
                continue;

            AbilityCardDefinitionSO card = i < catalogCards.Count ? catalogCards[i] : null;
            if (card == null)
            {
                slotView.Clear();
                continue;
            }

            AbilityCardCollectionState state = collectionManager != null
                ? collectionManager.GetCardState(card)
                : AbilityCardCollectionState.Locked;
            bool visible = state != AbilityCardCollectionState.Locked;
            slotView.SetCard(
                card,
                state,
                visible,
                selected: card == selectedCardForPage,
                interactable: true,
                revealMode: AbilityCardRevealMode.None,
                initializationMode: AbilityCardViewInitializationMode.FrontOnly);
        }
    }

    private void RefreshPaging()
    {
        int pageCount = GetPageCount();
        int pageNumber = pageCount <= 0 ? 0 : _currentPageIndex + 1;

        if (pageLabelText != null)
            pageLabelText.text = GameLocalizationService.Instance.Format(
                "ability.page_format",
                pageLabelFormat,
                Mathf.Max(1, pageNumber),
                Mathf.Max(1, pageCount));

        if (previousPageButton != null)
            previousPageButton.interactable = _currentPageIndex > 0 && !_isSwitchingPage;

        if (nextPageButton != null)
            nextPageButton.interactable = _currentPageIndex < pageCount - 1 && !_isSwitchingPage;
    }

    private void RefreshDetailPanel()
    {
        if (_selectedCard == null)
        {
            if (detailNameText != null)
                detailNameText.text = string.Empty;
            if (detailDescriptionText != null)
                detailDescriptionText.text = string.Empty;
            if (detailStateText != null)
                detailStateText.text = string.Empty;
            HideExtraViews(_deriveViews);
            return;
        }

        AbilityCardCollectionState state = collectionManager != null
            ? collectionManager.GetCardState(_selectedCard)
            : AbilityCardCollectionState.Locked;

        if (detailNameText != null)
            detailNameText.text = state == AbilityCardCollectionState.Locked
                ? GameLocalizationService.Instance.Get("ability.locked_name", "???")
                : _selectedCard.DisplayName;

        if (detailDescriptionText != null)
            detailDescriptionText.text = state == AbilityCardCollectionState.Locked
                ? GameLocalizationService.Instance.Get("ability.undiscovered_description", "Undiscovered ability card.")
                : _selectedCard.Description;

        if (detailStateText != null)
            detailStateText.text = GetStateLabel(state);

        RefreshDerivePreview();
    }

    private void RefreshDerivePreview()
    {
        if (deriveCardsRoot == null || deriveCardViewPrefab == null || _selectedCard == null)
        {
            HideExtraViews(_deriveViews);
            return;
        }

        AbilityCardDefinitionSO[] deriveCards = _selectedCard.deriveCards;
        int count = deriveCards != null ? deriveCards.Length : 0;
        EnsureViewCount(_deriveViews, count, deriveCardsRoot, deriveCardViewPrefab, OnGridCardClicked);

        for (int i = 0; i < _deriveViews.Count; i++)
        {
            AbilityCardView view = _deriveViews[i];
            bool active = i < count;
            view.gameObject.SetActive(active);
            if (!active)
                continue;

            AbilityCardDefinitionSO deriveCard = deriveCards[i];
            AbilityCardCollectionState state = collectionManager != null
                ? collectionManager.GetCardState(deriveCard)
                : AbilityCardCollectionState.Locked;
            view.SetCard(
                deriveCard,
                state,
                selected: deriveCard == _selectedCard,
                interactable: true,
                revealMode: AbilityCardRevealMode.None,
                initializationMode: AbilityCardViewInitializationMode.FrontOnly);
        }
    }

    private void EnsureSlotViews()
    {
        int requiredSlotCount = GetInitializedSlotCount();
        if (_slotViews.Count == requiredSlotCount && AreSlotViewsValid())
            return;

        ClearSlotViews();

        if (cardsRoot == null || slotPrefabObject == null)
            return;

        for (int i = 0; i < requiredSlotCount; i++)
        {
            GameObject slotObject = Instantiate(slotPrefabObject, cardsRoot);
            slotObject.name = $"{slotPrefabObject.name}_{i + 1:00}";

            AbilityCardSlotView slotView = slotObject.GetComponent<AbilityCardSlotView>();
            if (slotView == null)
                slotView = slotObject.GetComponentInChildren<AbilityCardSlotView>(true);
            if (slotView == null)
                slotView = slotObject.AddComponent<AbilityCardSlotView>();

            AbilityCardView cardView = slotView.CardView;
            if (cardView == null)
            {
                Debug.LogWarning($"[AbilityCards] Slot prefab '{slotPrefabObject.name}' is missing AbilityCardView.", this);
                if (Application.isPlaying)
                    Destroy(slotObject);
                else
                    DestroyImmediate(slotObject);
                continue;
            }

            cardView.Clicked += OnGridCardClicked;
            cardView.InspectRequested += OnInspectRequested;
            _slotViews.Add(slotView);
        }
    }

    private bool AreSlotViewsValid()
    {
        for (int i = 0; i < _slotViews.Count; i++)
        {
            if (_slotViews[i] == null || _slotViews[i].CardView == null)
                return false;
        }

        return true;
    }

    private void ClearSlotViews()
    {
        for (int i = 0; i < _slotViews.Count; i++)
        {
            AbilityCardSlotView slotView = _slotViews[i];
            if (slotView == null)
                continue;

            GameObject slotObject = slotView.gameObject;
            if (Application.isPlaying)
                Destroy(slotObject);
            else
                DestroyImmediate(slotObject);
        }

        _slotViews.Clear();
    }

    private void OnGridCardClicked(AbilityCardView view)
    {
        if (view == null || view.Card == null)
            return;

        _selectedCard = view.Card;
        SetStatus(GameLocalizationService.Instance.Format("ability.selected_card_format", "Selected card: {0}", _selectedCard.DisplayName));
        RefreshAll();
    }

    private void OnInspectRequested(AbilityCardView view)
    {
        if (view == null || view.Card == null)
            return;

        ResolveUiController();
        if (uiController == null || !uiController.OpenAffixCollectionBrowse(view.Card))
            return;

        SetStatus(GameLocalizationService.Instance.Format("ability.opened_affix_view_format", "Opened affix view: {0}", view.Card.DisplayName));
    }

    private void EnsureViewCount(
        List<AbilityCardView> pool,
        int count,
        RectTransform root,
        AbilityCardView prefab,
        Action<AbilityCardView> clickHandler)
    {
        while (pool.Count < count)
        {
            AbilityCardView view = Instantiate(prefab, root);
            if (clickHandler != null)
                view.Clicked += clickHandler;
            view.InspectRequested += OnInspectRequested;
            pool.Add(view);
        }
    }

    private static void HideExtraViews(List<AbilityCardView> pool)
    {
        for (int i = 0; i < pool.Count; i++)
            pool[i].gameObject.SetActive(false);
    }

    private void WireUiIfNeeded()
    {
        if (_uiWired)
            return;

        if (previousPageButton != null)
        {
            previousPageButton.onClick.RemoveListener(PreviousPage);
            previousPageButton.onClick.AddListener(PreviousPage);
        }

        if (nextPageButton != null)
        {
            nextPageButton.onClick.RemoveListener(NextPage);
            nextPageButton.onClick.AddListener(NextPage);
        }

        _uiWired = true;
    }

    private void RequestPage(int pageIndex, bool animate)
    {
        int pageCount = GetPageCount();
        int clampedIndex = Mathf.Clamp(pageIndex, 0, Mathf.Max(0, pageCount - 1));
        if (clampedIndex == _currentPageIndex && !_isSwitchingPage)
            return;

        if (_isSwitchingPage)
        {
            _queuedPageIndex = clampedIndex;
            _hasQueuedPage = true;
            return;
        }

        bool shouldAnimate = animate && pageFlipRoot != null && pageFlipDuration > 0f;
        if (!shouldAnimate)
        {
            _currentPageIndex = clampedIndex;
            RefreshAll();
            return;
        }

        if (_pageFlipRoutine != null)
            StopCoroutine(_pageFlipRoutine);

        _pageFlipRoutine = StartCoroutine(PlayPageFlipAndRefresh(clampedIndex));
    }

    private IEnumerator PlayPageFlipAndRefresh(int pageIndex)
    {
        _isSwitchingPage = true;
        RefreshPaging();
        SetPageFlipVisible(true);

        if (pageFlipAnimator != null)
        {
            pageFlipAnimator.Rebind();
            pageFlipAnimator.Update(0f);
        }

        float switchTime = Mathf.Clamp01(switchPageAtNormalizedTime) * Mathf.Max(0f, pageFlipDuration);
        if (switchTime > 0f)
            yield return BuildFlipWait(switchTime);

        _currentPageIndex = pageIndex;
        RefreshAll();

        float remain = Mathf.Max(0f, pageFlipDuration - switchTime);
        if (remain > 0f)
            yield return BuildFlipWait(remain);

        _isSwitchingPage = false;
        _pageFlipRoutine = null;
        RefreshPaging();

        if (hidePageFlipWhenIdle)
            SetPageFlipVisible(false);

        if (!_hasQueuedPage)
            yield break;

        int queuedIndex = _queuedPageIndex;
        _hasQueuedPage = false;
        _queuedPageIndex = -1;
        if (queuedIndex != _currentPageIndex)
            RequestPage(queuedIndex, animate: true);
    }

    private object BuildFlipWait(float duration)
    {
        if (useUnscaledTimeForFlip)
            return new WaitForSecondsRealtime(duration);
        return new WaitForSeconds(duration);
    }

    private void StopPageFlipTransition()
    {
        if (_pageFlipRoutine != null)
        {
            StopCoroutine(_pageFlipRoutine);
            _pageFlipRoutine = null;
        }

        _isSwitchingPage = false;
        _hasQueuedPage = false;
        _queuedPageIndex = -1;

        if (hidePageFlipWhenIdle)
            SetPageFlipVisible(false);
    }

    private void SetPageFlipVisible(bool visible)
    {
        if (pageFlipRoot != null && pageFlipRoot.activeSelf != visible)
            pageFlipRoot.SetActive(visible);
    }

    private IReadOnlyList<AbilityCardDefinitionSO> GetCatalogCards()
    {
        if (collectionManager != null && collectionManager.Catalog != null && collectionManager.Catalog.cards != null)
            return collectionManager.Catalog.cards;

        if (collectionManager != null)
            return collectionManager.AllCards;

        return Array.Empty<AbilityCardDefinitionSO>();
    }

    private AbilityCardDefinitionSO ResolveSelectedCardForCurrentPage(
        IReadOnlyList<AbilityCardDefinitionSO> catalogCards,
        int pageStart,
        int pageEndExclusive)
    {
        if (catalogCards == null || catalogCards.Count == 0)
            return null;

        if (IsCardVisibleOnCurrentPage(_selectedCard, catalogCards, pageStart, pageEndExclusive))
            return _selectedCard;

        for (int i = pageStart; i < pageEndExclusive; i++)
        {
            AbilityCardDefinitionSO candidate = i < catalogCards.Count ? catalogCards[i] : null;
            if (candidate == null)
                continue;

            AbilityCardCollectionState state = collectionManager != null
                ? collectionManager.GetCardState(candidate)
                : AbilityCardCollectionState.Locked;
            if (ShouldDisplayCard(candidate, state))
                return candidate;
        }

        return null;
    }

    private bool IsCardVisibleOnCurrentPage(
        AbilityCardDefinitionSO card,
        IReadOnlyList<AbilityCardDefinitionSO> catalogCards,
        int pageStart,
        int pageEndExclusive)
    {
        if (card == null || catalogCards == null)
            return false;

        for (int i = pageStart; i < pageEndExclusive; i++)
        {
            AbilityCardDefinitionSO candidate = i < catalogCards.Count ? catalogCards[i] : null;
            if (candidate != card)
                continue;

            AbilityCardCollectionState state = collectionManager != null
                ? collectionManager.GetCardState(candidate)
                : AbilityCardCollectionState.Locked;
            return ShouldDisplayCard(candidate, state);
        }

        return false;
    }

    private bool ShouldDisplayCard(AbilityCardDefinitionSO card, AbilityCardCollectionState state)
    {
        if (card == null)
            return false;

        return state != AbilityCardCollectionState.Locked;
    }

    private int GetPageCount()
    {
        int cardCount = GetInitializedSlotCount();
        return Mathf.Max(1, Mathf.CeilToInt(cardCount / (float)GetSlotCapacity()));
    }

    private int GetInitializedSlotCount()
    {
        return Mathf.Max(0, GetCatalogCards().Count);
    }

    private int GetSlotCapacity()
    {
        return Mathf.Max(1, slotsPerPage);
    }

    private void ClampPageIndex()
    {
        _currentPageIndex = Mathf.Clamp(_currentPageIndex, 0, Mathf.Max(0, GetPageCount() - 1));
    }

    private void ResolveCollectionManager()
    {
        if (collectionManager != null || !autoResolveCollectionManager)
            return;

        collectionManager = GetComponentInParent<AbilityCardCollectionManager>();
        if (collectionManager == null)
            collectionManager = FindObjectOfType<AbilityCardCollectionManager>(true);
    }

    private void ResolveUiController()
    {
        if (uiController != null || !autoResolveUiController)
            return;

        uiController = GetComponentInParent<AbilityCardUiController>();
        if (uiController == null)
            uiController = FindObjectOfType<AbilityCardUiController>(true);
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
        RefreshAll();
    }

    private void OnPlayerSpawned(PlayerController _)
    {
        if (collectionManager != null)
            return;

        ResolveCollectionManager();
        ResolveUiController();
        BindCollectionManager(collectionManager);
        RefreshAll();
    }

    private void SetStatus(string value)
    {
        if (statusText != null)
            statusText.text = value ?? string.Empty;
    }

    private void OnLanguageChanged(GameLanguage _)
    {
        RefreshAll();
    }

    private static string GetStateLabel(AbilityCardCollectionState state)
    {
        return state switch
        {
            AbilityCardCollectionState.Discovered => GameLocalizationService.Instance.Get("ability.state.discovered", "Discovered"),
            AbilityCardCollectionState.Unlocked => GameLocalizationService.Instance.Get("ability.state.unlocked", "Unlocked"),
            _ => GameLocalizationService.Instance.Get("ability.state.locked", "Locked")
        };
    }
}
