using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public sealed class InGameMenuController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private GameObject menuRoot;
    [SerializeField] private TabbedPageController tabController;
    [SerializeField] private InGameInventoryPageController inventoryPageController;

    [Header("Behavior")]
    [SerializeField] private bool animatePageSwitchWhenOpeningMenu = true;

    [SerializeField] private bool pauseGameWhenOpen = true;
    [SerializeField] private bool disablePlayerControllerWhenOpen = true;
    [SerializeField] private bool showCursorWhenOpen = true;
    [SerializeField] private bool hideCursorWhenClosed;
    [SerializeField] private int defaultOpenPageIndex;

    [Header("Input Map")]
    [SerializeField] private bool switchToUiActionMapWhenOpen = true;
    [SerializeField] private PlayerInput playerInput;
    [SerializeField] private string gameplayActionMapName = "Player";
    [SerializeField] private string uiActionMapName = "UI";

    [Header("Flip Overlay")]
    [SerializeField] private bool enableFlipOverlay = true;
    [SerializeField] private GameObject flipOverlayRoot;
    [SerializeField] private Animator flipOverlayAnimator;
    [SerializeField] private string flipTrigger = "Flip";
    [SerializeField] private float flipDuration = 0.35f;
    [SerializeField] [Range(0f, 1f)] private float switchPageAtNormalizedTime = 0.5f;
    [SerializeField] private bool hideFlipOverlayWhenIdle = true;
    [SerializeField] private bool useUnscaledTimeForFlip = true;
    [SerializeField] private bool skipFlipWhenPageUnchanged = true;

    public bool IsOpen => _isOpen;
    public bool IsSwitchingPage => _isSwitchingPage;

    private bool _isOpen;
    private bool _isSwitchingPage;
    private bool _pausedByMenu;
    private bool _disabledPlayerByMenu;
    private string _cachedActionMapName;
    private float _cachedTimeScale = 1f;
    private Coroutine _flipRoutine;
    private bool _hasQueuedPage;
    private int _queuedPageIndex = -1;
    private PlayerController playerController;

    private void Awake()
    {
        ResolvePlayerInput();
        if (tabController == null)
            tabController = GetComponentInChildren<TabbedPageController>(true);

        if (tabController != null)
        {
            tabController.SetTabSelectionHandler(OnTabSelectionRequested);
            tabController.SetTabCloseHandler(OnTabCloseRequested);
        }

        inventoryPageController?.SetPlayerController(playerController);

        if (menuRoot != null)
            menuRoot.SetActive(false);

        if (hideFlipOverlayWhenIdle)
            SetFlipOverlayVisible(false);
    }

    private void OnEnable()
    {
        PlayerController.Spawned += OnPlayerSpawned;
        PlayerController.Despawned += OnPlayerDespawned;
        GameLocalizationService.Instance.ApplyStaticBindings(gameObject, "global");
    }

    private void OnDisable()
    {
        PlayerController.Despawned -= OnPlayerDespawned;
        PlayerController.Spawned -= OnPlayerSpawned;
        StopPageTransition();
        RestoreGameState();
    }

    public void ToggleMenu()
    {
        if (_isOpen)
            CloseMenu();
        else
            OpenMenu();
    }

    public void OpenMenu()
    {
        OpenMenuInternal(defaultOpenPageIndex);
    }

    public void CloseMenu()
    {
        if (!_isOpen)
            return;

        inventoryPageController?.HandleMenuClosed();

        if (InventoryService.HasInstance)
            InventoryService.Instance.SaveStateToSelectedSlot();
        playerController?.SavePersistentState(GameSaveService.HasInstance ? GameSaveService.Instance : null);

        _isOpen = false;
        StopPageTransition();
        tabController?.ClearSelection(hidePages: true);
        if (menuRoot != null)
            menuRoot.SetActive(false);

        RestoreGameState();
    }

    public void OpenInventoryPage()
    {
        OpenMenuAtPageId("Inventory");
    }

    public void OpenSkillsPage()
    {
        OpenMenuAtPageId("Skills");
    }

    public void OpenSystemPage()
    {
        OpenMenuAtPageId("System");
    }

    public void OpenMenuAtPageId(string pageId)
    {
        if (tabController == null)
        {
            if (!_isOpen)
                OpenMenu();
            return;
        }

        if (!tabController.TryGetPageIndexById(pageId, out int pageIndex))
            return;

        if (!_isOpen)
        {
            OpenMenuInternal(pageIndex);
            if (animatePageSwitchWhenOpeningMenu)
                PlayFlipOverlayOnly();
            return;
        }

        RequestPage(pageIndex, animate: true);
    }

    public bool IsOpenAtPageId(string pageId)
    {
        if (!_isOpen || tabController == null || string.IsNullOrWhiteSpace(pageId))
            return false;

        int currentIndex = tabController.CurrentPageIndex;
        if (currentIndex < 0 || currentIndex >= tabController.PageCount)
            return false;

        string currentPageId = tabController.GetPageId(currentIndex);
        return !string.IsNullOrWhiteSpace(currentPageId) &&
               string.Equals(currentPageId.Trim(), pageId.Trim(), System.StringComparison.OrdinalIgnoreCase);
    }

    public void ToggleMenuAtPageId(string pageId)
    {
        if (IsOpenAtPageId(pageId))
        {
            CloseMenu();
            return;
        }

        OpenMenuAtPageId(pageId);
    }

    public void OpenMenuAtPageIndex(int pageIndex)
    {
        if (!_isOpen)
        {
            OpenMenuInternal(pageIndex);
            if (animatePageSwitchWhenOpeningMenu)
                PlayFlipOverlayOnly();
            return;
        }

        RequestPage(pageIndex, animate: true);
    }

    private void RestoreGameState()
    {
        if (_pausedByMenu)
        {
            Time.timeScale = _cachedTimeScale;
            _pausedByMenu = false;
        }

        if (_disabledPlayerByMenu && playerController != null)
        {
            playerController.enabled = true;
            _disabledPlayerByMenu = false;
        }

        if (hideCursorWhenClosed)
        {
            Cursor.visible = false;
            Cursor.lockState = CursorLockMode.Locked;
        }

        RestoreGameplayActionMap();
    }

    private void OnTabSelectionRequested(int pageIndex)
    {
        if (!_isOpen)
            OpenMenu();

        RequestPage(pageIndex, animate: true);
    }

    private void OnTabCloseRequested(int pageIndex)
    {
        if (!_isOpen || tabController == null || tabController.CurrentPageIndex != pageIndex)
            return;

        CloseMenu();
    }

    private void OpenMenuInternal(int initialPageIndex)
    {
        if (_isOpen)
            return;

        _isOpen = true;

        if (menuRoot != null)
            menuRoot.SetActive(true);

        if (tabController != null)
        {
            tabController.ShowPage(initialPageIndex);
            RefreshOpenedPageImmediately(initialPageIndex);
        }

        SwitchToUiActionMap();

        if (pauseGameWhenOpen)
        {
            _cachedTimeScale = Time.timeScale;
            Time.timeScale = 0f;
            _pausedByMenu = true;
        }

        if (disablePlayerControllerWhenOpen && playerController != null && playerController.enabled)
        {
            playerController.enabled = false;
            _disabledPlayerByMenu = true;
        }

        if (showCursorWhenOpen)
        {
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }
    }

    private void RequestPage(int pageIndex, bool animate)
    {
        if (tabController == null || tabController.PageCount <= 0)
            return;

        int clampedIndex = Mathf.Clamp(pageIndex, 0, tabController.PageCount - 1);

        if (_isSwitchingPage)
        {
            _queuedPageIndex = clampedIndex;
            _hasQueuedPage = true;
            return;
        }

        if (skipFlipWhenPageUnchanged && tabController.CurrentPageIndex == clampedIndex)
            return;

        bool shouldAnimate = animate &&
                             enableFlipOverlay &&
                             flipOverlayRoot != null &&
                             flipDuration > 0f;

        if (!shouldAnimate)
        {
            tabController.ShowPage(clampedIndex);
            RefreshOpenedPageImmediately(clampedIndex);
            return;
        }

        if (_flipRoutine != null)
            StopCoroutine(_flipRoutine);

        _flipRoutine = StartCoroutine(PlayFlipAndShowPage(clampedIndex));
    }

    private IEnumerator PlayFlipAndShowPage(int pageIndex)
    {
        _isSwitchingPage = true;
        SetFlipOverlayVisible(true);

        if (flipOverlayAnimator != null && !string.IsNullOrWhiteSpace(flipTrigger))
            flipOverlayAnimator.SetTrigger(flipTrigger);

        float switchTime = Mathf.Clamp01(switchPageAtNormalizedTime) * Mathf.Max(0f, flipDuration);
        if (switchTime > 0f)
            yield return BuildFlipWait(switchTime);

        tabController?.ShowPage(pageIndex);
        RefreshOpenedPageImmediately(pageIndex);

        float remain = Mathf.Max(0f, flipDuration - switchTime);
        if (remain > 0f)
            yield return BuildFlipWait(remain);

        _isSwitchingPage = false;
        _flipRoutine = null;

        if (hideFlipOverlayWhenIdle)
            SetFlipOverlayVisible(false);

        if (!_hasQueuedPage)
            yield break;

        int queuedIndex = _queuedPageIndex;
        _hasQueuedPage = false;
        _queuedPageIndex = -1;

        if (tabController != null && queuedIndex != tabController.CurrentPageIndex)
            RequestPage(queuedIndex, animate: true);
    }

    private void PlayFlipOverlayOnly()
    {
        bool shouldAnimate = enableFlipOverlay &&
                             flipOverlayRoot != null &&
                             flipDuration > 0f;
        if (!shouldAnimate)
            return;

        if (_flipRoutine != null)
            StopCoroutine(_flipRoutine);

        _flipRoutine = StartCoroutine(PlayFlipOverlayOnlyRoutine());
    }

    private IEnumerator PlayFlipOverlayOnlyRoutine()
    {
        _isSwitchingPage = true;
        SetFlipOverlayVisible(true);

        if (flipOverlayAnimator != null && !string.IsNullOrWhiteSpace(flipTrigger))
            flipOverlayAnimator.SetTrigger(flipTrigger);

        yield return BuildFlipWait(flipDuration);

        _isSwitchingPage = false;
        _flipRoutine = null;

        if (hideFlipOverlayWhenIdle)
            SetFlipOverlayVisible(false);

        if (!_hasQueuedPage)
            yield break;

        int queuedIndex = _queuedPageIndex;
        _hasQueuedPage = false;
        _queuedPageIndex = -1;

        if (tabController != null && queuedIndex != tabController.CurrentPageIndex)
            RequestPage(queuedIndex, animate: true);
    }

    private void RefreshOpenedPageImmediately(int pageIndex)
    {
        if (tabController == null)
            return;

        RectTransform pageRoot = tabController.GetPageRoot(pageIndex);
        if (pageRoot == null)
            return;

        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(pageRoot);
        Canvas.ForceUpdateCanvases();
    }

    private object BuildFlipWait(float duration)
    {
        if (useUnscaledTimeForFlip)
            return new WaitForSecondsRealtime(duration);
        return new WaitForSeconds(duration);
    }

    private void StopPageTransition()
    {
        if (_flipRoutine != null)
        {
            StopCoroutine(_flipRoutine);
            _flipRoutine = null;
        }

        _isSwitchingPage = false;
        _hasQueuedPage = false;
        _queuedPageIndex = -1;

        if (hideFlipOverlayWhenIdle)
            SetFlipOverlayVisible(false);
    }

    private void SetFlipOverlayVisible(bool visible)
    {
        if (flipOverlayRoot != null && flipOverlayRoot.activeSelf != visible)
            flipOverlayRoot.SetActive(visible);
    }

    private void ResolvePlayerInput()
    {
        if (playerInput != null)
            return;

        if (playerController != null && playerController.InputSource is Component inputSourceComponent)
            playerInput = inputSourceComponent.GetComponent<PlayerInput>();

        if (playerInput == null)
            playerInput = FindObjectOfType<PlayerInput>(true);
    }

    private void OnPlayerSpawned(PlayerController player)
    {
        if (player == null)
            return;

        SetPlayerController(player);
    }

    private void OnPlayerDespawned(PlayerController _)
    {
        if (playerController == _)
            SetPlayerController(null);
    }

    public void SetPlayerController(PlayerController player)
    {
        if (playerController == player)
            return;

        playerController = player;
        ResolvePlayerInput();
        inventoryPageController?.SetPlayerController(player);
    }

    private void SwitchToUiActionMap()
    {
        if (!switchToUiActionMapWhenOpen)
            return;

        ResolvePlayerInput();
        if (playerInput == null || playerInput.actions == null)
            return;

        InputActionMap currentMap = playerInput.currentActionMap;
        _cachedActionMapName = currentMap != null && !string.IsNullOrWhiteSpace(currentMap.name)
            ? currentMap.name
            : gameplayActionMapName;

        if (string.IsNullOrWhiteSpace(uiActionMapName))
            return;

        InputActionMap uiMap = playerInput.actions.FindActionMap(uiActionMapName, throwIfNotFound: false);
        if (uiMap == null)
            return;

        if (currentMap != null && string.Equals(currentMap.name, uiActionMapName, System.StringComparison.Ordinal))
            return;

        playerInput.SwitchCurrentActionMap(uiActionMapName);
    }

    private void RestoreGameplayActionMap()
    {
        if (!switchToUiActionMapWhenOpen)
            return;

        ResolvePlayerInput();
        if (playerInput == null || playerInput.actions == null)
            return;

        string targetMapName = !string.IsNullOrWhiteSpace(_cachedActionMapName)
            ? _cachedActionMapName
            : gameplayActionMapName;
        _cachedActionMapName = string.Empty;

        if (string.IsNullOrWhiteSpace(targetMapName))
            return;

        InputActionMap targetMap = playerInput.actions.FindActionMap(targetMapName, throwIfNotFound: false);
        if (targetMap == null)
            return;

        InputActionMap currentMap = playerInput.currentActionMap;
        if (currentMap != null && string.Equals(currentMap.name, targetMapName, System.StringComparison.Ordinal))
            return;

        playerInput.SwitchCurrentActionMap(targetMapName);
    }
}
