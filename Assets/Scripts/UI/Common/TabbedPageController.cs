using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class TabbedPageController : MonoBehaviour
{
    private sealed class PointerHoverRelay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler
    {
        public event Action PointerEntered;
        public event Action PointerExited;
        public event Action PointerDowned;

        public void OnPointerEnter(PointerEventData eventData)
        {
            PointerEntered?.Invoke();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            PointerExited?.Invoke();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData != null && eventData.button != PointerEventData.InputButton.Left)
                return;

            PointerDowned?.Invoke();
        }
    }

    [Serializable]
    public sealed class TabPage
    {
        public string pageId;
        public Toggle tabToggle;
        public GameObject pageRoot;

        [NonSerialized] public RectTransform tabRect;
        [NonSerialized] public Vector2 baseAnchoredPosition;
        [NonSerialized] public float currentVelocityX;
        [NonSerialized] public bool basePositionCaptured;
    }

    [SerializeField] private TabPage[] pages;
    [SerializeField] private int defaultPageIndex;

    [Header("Tab Hover Animation")]
    [SerializeField] private bool enableTabHoverOffset = true;
    [SerializeField] private float tabHoverOffsetX = 24f;
    [SerializeField, Min(0f)] private float tabHoverOffsetDuration = 0.12f;
    [SerializeField] private bool useUnscaledTimeForTabHoverOffset = true;

    [Header("Tab Close Behavior")]
    [SerializeField] private bool allowCloseCurrentPageByClickingSelectedTab = true;

    public event Action<int, int> PageChanged;

    public int CurrentPageIndex { get; private set; } = -1;
    public int PageCount => pages != null ? pages.Length : 0;
    public int DefaultPageIndex => defaultPageIndex;

    private bool _initialized;
    private Action<int> _tabSelectionHandler;
    private Action<int> _tabCloseHandler;
    private bool _suppressToggleCallbacks;
    private readonly HashSet<int> _hoveredTabIndices = new();
    private int _pendingUserClickedTabIndex = -1;

    private void Awake()
    {
        Initialize();
        ShowPage(defaultPageIndex);
        ApplyTabOffsetsImmediate();
    }

    private void Update()
    {
        UpdateTabOffsets();
    }

    public void ShowPage(int index)
    {
        if (pages == null || pages.Length == 0)
            return;

        int clamped = Mathf.Clamp(index, 0, pages.Length - 1);
        int previousPageIndex = CurrentPageIndex;
        CurrentPageIndex = clamped;

        for (int i = 0; i < pages.Length; i++)
        {
            bool selected = i == clamped;
            TabPage page = pages[i];
            if (page.pageRoot != null)
                page.pageRoot.SetActive(selected);
            if (page.tabToggle != null)
            {
                _suppressToggleCallbacks = true;
                page.tabToggle.isOn = selected;
                _suppressToggleCallbacks = false;
            }
        }

        if (previousPageIndex != clamped)
            PageChanged?.Invoke(previousPageIndex, clamped);
    }

    public void SetTabSelectionHandler(Action<int> handler)
    {
        _tabSelectionHandler = handler;
    }

    public void SetTabCloseHandler(Action<int> handler)
    {
        _tabCloseHandler = handler;
    }

    public void ClearSelection(bool hidePages = true)
    {
        if (pages == null || pages.Length == 0)
            return;

        int previousPageIndex = CurrentPageIndex;
        CurrentPageIndex = -1;

        for (int i = 0; i < pages.Length; i++)
        {
            TabPage page = pages[i];
            if (page == null)
                continue;

            if (hidePages && page.pageRoot != null)
                page.pageRoot.SetActive(false);
            if (page.tabToggle != null)
            {
                _suppressToggleCallbacks = true;
                page.tabToggle.isOn = false;
                _suppressToggleCallbacks = false;
            }
        }

        ApplyTabOffsetsImmediate();
        if (previousPageIndex != -1)
            PageChanged?.Invoke(previousPageIndex, -1);
    }

    public void ShowPageById(string pageId)
    {
        if (TryGetPageIndexById(pageId, out int pageIndex))
            ShowPage(pageIndex);
    }

    public void ShowDefaultPage()
    {
        ShowPage(defaultPageIndex);
    }

    public bool TryGetPageIndexById(string pageId, out int pageIndex)
    {
        pageIndex = -1;
        if (string.IsNullOrWhiteSpace(pageId) || pages == null)
            return false;

        string target = pageId.Trim();
        for (int i = 0; i < pages.Length; i++)
        {
            string id = pages[i].pageId;
            if (!string.IsNullOrWhiteSpace(id) &&
                string.Equals(id.Trim(), target, StringComparison.OrdinalIgnoreCase))
            {
                pageIndex = i;
                return true;
            }
        }

        return false;
    }

    public string GetPageId(int index)
    {
        if (pages == null || pages.Length == 0)
            return string.Empty;

        int clamped = Mathf.Clamp(index, 0, pages.Length - 1);
        return pages[clamped].pageId;
    }

    public RectTransform GetPageRoot(int index)
    {
        if (pages == null || pages.Length == 0)
            return null;

        int clamped = Mathf.Clamp(index, 0, pages.Length - 1);
        GameObject pageRoot = pages[clamped].pageRoot;
        return pageRoot != null ? pageRoot.transform as RectTransform : null;
    }

    public bool TryGetPageRootById(string pageId, out RectTransform pageRoot)
    {
        pageRoot = null;
        if (!TryGetPageIndexById(pageId, out int pageIndex))
            return false;

        pageRoot = GetPageRoot(pageIndex);
        return pageRoot != null;
    }

    private void Initialize()
    {
        if (_initialized || pages == null)
            return;

        for (int i = 0; i < pages.Length; i++)
        {
            int capturedIndex = i;
            Toggle tabToggle = pages[i].tabToggle;
            if (tabToggle != null)
            {
                CacheTabBasePosition(pages[i]);
                tabToggle.onValueChanged.AddListener(isOn => HandleTabToggleValueChanged(capturedIndex, isOn));
                RegisterHoverCallbacks(
                    tabToggle.gameObject,
                    () => OnTabPointerEntered(capturedIndex),
                    () => OnTabPointerExited(capturedIndex),
                    () => OnTabPointerDown(capturedIndex));
            }
        }

        _initialized = true;
    }

    private void HandleTabSelectionRequested(int pageIndex)
    {
        if (_tabSelectionHandler != null)
        {
            _tabSelectionHandler.Invoke(pageIndex);
            return;
        }

        ShowPage(pageIndex);
    }

    private void HandleTabCloseRequested(int pageIndex)
    {
        if (_tabCloseHandler != null)
        {
            _tabCloseHandler.Invoke(pageIndex);
            return;
        }

        ClearSelection();
    }

    private void HandleTabToggleValueChanged(int pageIndex, bool isOn)
    {
        if (_suppressToggleCallbacks)
            return;

        if (isOn)
        {
            HandleTabSelectionRequested(pageIndex);
            if (_pendingUserClickedTabIndex == pageIndex)
                _pendingUserClickedTabIndex = -1;
            return;
        }

        bool shouldCloseCurrentPage = allowCloseCurrentPageByClickingSelectedTab &&
                                      pageIndex == CurrentPageIndex &&
                                      _pendingUserClickedTabIndex == pageIndex;
        if (_pendingUserClickedTabIndex == pageIndex)
            _pendingUserClickedTabIndex = -1;

        if (shouldCloseCurrentPage)
            HandleTabCloseRequested(pageIndex);
    }

    private void OnTabPointerEntered(int pageIndex)
    {
        _hoveredTabIndices.Add(pageIndex);
    }

    private void OnTabPointerExited(int pageIndex)
    {
        _hoveredTabIndices.Remove(pageIndex);
    }

    private void OnTabPointerDown(int pageIndex)
    {
        if (_suppressToggleCallbacks)
            return;

        _pendingUserClickedTabIndex = pageIndex;
    }

    private void UpdateTabOffsets()
    {
        if (!enableTabHoverOffset || pages == null || pages.Length == 0)
            return;

        float deltaTime = useUnscaledTimeForTabHoverOffset ? Time.unscaledDeltaTime : Time.deltaTime;
        for (int i = 0; i < pages.Length; i++)
        {
            TabPage page = pages[i];
            if (page == null)
                continue;

            RectTransform tabRect = ResolveTabRect(page);
            if (tabRect == null)
                continue;

            float targetX = page.baseAnchoredPosition.x + (IsTabOffsetActive(i) ? tabHoverOffsetX : 0f);
            Vector2 anchoredPosition = tabRect.anchoredPosition;
            float nextX;
            if (tabHoverOffsetDuration <= 0f || deltaTime <= 0f)
            {
                nextX = targetX;
                page.currentVelocityX = 0f;
            }
            else
            {
                nextX = Mathf.SmoothDamp(
                    anchoredPosition.x,
                    targetX,
                    ref page.currentVelocityX,
                    tabHoverOffsetDuration,
                    Mathf.Infinity,
                    deltaTime);
            }

            if (Mathf.Approximately(anchoredPosition.x, nextX))
                continue;

            tabRect.anchoredPosition = new Vector2(nextX, page.baseAnchoredPosition.y);
        }
    }

    private void ApplyTabOffsetsImmediate()
    {
        if (pages == null)
            return;

        for (int i = 0; i < pages.Length; i++)
        {
            TabPage page = pages[i];
            if (page == null)
                continue;

            RectTransform tabRect = ResolveTabRect(page);
            if (tabRect == null)
                continue;

            float targetX = page.baseAnchoredPosition.x + (IsTabOffsetActive(i) ? tabHoverOffsetX : 0f);
            page.currentVelocityX = 0f;
            tabRect.anchoredPosition = new Vector2(targetX, page.baseAnchoredPosition.y);
        }
    }

    private bool IsTabOffsetActive(int pageIndex)
    {
        return pageIndex == CurrentPageIndex || _hoveredTabIndices.Contains(pageIndex);
    }

    private static void RegisterHoverCallbacks(GameObject target, Action onEnter, Action onExit, Action onClick)
    {
        if (target == null)
            return;

        PointerHoverRelay relay = target.GetComponent<PointerHoverRelay>();
        if (relay == null)
            relay = target.AddComponent<PointerHoverRelay>();

        if (onEnter != null)
            relay.PointerEntered += onEnter;
        if (onExit != null)
            relay.PointerExited += onExit;
        if (onClick != null)
            relay.PointerDowned += onClick;
    }

    private static RectTransform ResolveTabRect(TabPage page)
    {
        if (page == null)
            return null;

        if (page.tabRect != null)
            return page.tabRect;

        page.tabRect = page.tabToggle != null ? page.tabToggle.transform as RectTransform : null;
        if (page.tabRect != null && !page.basePositionCaptured)
        {
            page.baseAnchoredPosition = page.tabRect.anchoredPosition;
            page.basePositionCaptured = true;
        }

        return page.tabRect;
    }

    private static void CacheTabBasePosition(TabPage page)
    {
        RectTransform tabRect = ResolveTabRect(page);
        if (tabRect == null)
            return;

        page.baseAnchoredPosition = tabRect.anchoredPosition;
        page.basePositionCaptured = true;
        page.currentVelocityX = 0f;
    }

    private void OnValidate()
    {
        if (pages == null || pages.Length == 0)
            defaultPageIndex = 0;
        else
            defaultPageIndex = Mathf.Clamp(defaultPageIndex, 0, pages.Length - 1);
    }
}
