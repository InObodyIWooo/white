using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public sealed class GlobalUIManager : MonoBehaviour
{
    [Serializable]
    private sealed class SceneUiRule
    {
        public string sceneName = string.Empty;
        public bool gameplayContext = true;
        public bool showMainMenuRoot = false;
        public bool showGameplayHudRoot = true;
        public bool closeInGameMenuWhenEnter = true;
    }

    [Header("References")]
    [SerializeField] private InGameMenuController inGameMenu;
    [SerializeField] private InGameInventoryPageController inventoryPageController;
    [SerializeField] private GameObject mainMenuRoot;
    [SerializeField] private GameObject gameplayHudRoot;
    [SerializeField] private GameObject settingsPanelRoot;

    [Header("Pages")]
    [SerializeField] private string inventoryPageId = "Inventory";
    [SerializeField] private string skillsPageId = "Skills";
    [SerializeField] private string systemPageId = "System";

    [Header("Behavior")]
    [SerializeField] private bool hideHudWhenMenuOpen = true;
    [SerializeField] private bool autoApplySceneRuleOnEnable = true;
    [SerializeField] private bool defaultGameplayContext = true;
    [SerializeField] private bool keepMenuHotkeysEnabledAcrossActionMapSwitch = true;
    [SerializeField] private bool systemActionClosesOpenUiFirst = true;

    [Header("Scene UI Rules")]
    [SerializeField] private SceneUiRule[] sceneUiRules;

    [Header("Input Actions (Optional)")]
    [SerializeField] private InputActionReference openInventoryAction;
    [SerializeField] private InputActionReference openSkillsAction;
    [SerializeField] private InputActionReference openSystemAction;

    private bool _inventoryEnabledByManager;
    private bool _skillsEnabledByManager;
    private bool _systemEnabledByManager;
    private bool _lastMenuOpen;
    private bool _isGameplayContext = true;
    private bool _sceneWantsHud = true;

    private void Awake()
    {
        GameSettingsService settings = GameSettingsService.Instance;
        ApplySavedBindings(settings);

        if (inGameMenu == null)
            inGameMenu = FindObjectOfType<InGameMenuController>(true);
        if (inventoryPageController == null)
            inventoryPageController = FindObjectOfType<InGameInventoryPageController>(true);
    }

    private void OnEnable()
    {
        BindInputs();
        if (autoApplySceneRuleOnEnable)
            ApplySceneContext(SceneManager.GetActiveScene().name);
        else
            SyncHudVisibility(force: true);
    }

    private void OnDisable()
    {
        UnbindInputs();
    }

    private void LateUpdate()
    {
        if (inGameMenu == null && _isGameplayContext)
            inGameMenu = FindObjectOfType<InGameMenuController>(true);

        if (keepMenuHotkeysEnabledAcrossActionMapSwitch)
            EnsureMenuHotkeyActionsEnabled();

        if (inGameMenu == null)
            return;

        if (_lastMenuOpen != inGameMenu.IsOpen)
            SyncHudVisibility(force: true);
    }

    private void BindInputs()
    {
        BindAction(openInventoryAction, OnOpenInventoryPerformed, ref _inventoryEnabledByManager);
        BindAction(openSkillsAction, OnOpenSkillsPerformed, ref _skillsEnabledByManager);
        BindAction(openSystemAction, OnOpenSystemPerformed, ref _systemEnabledByManager);

        if (keepMenuHotkeysEnabledAcrossActionMapSwitch)
            EnsureMenuHotkeyActionsEnabled();
    }

    private void UnbindInputs()
    {
        UnbindAction(openInventoryAction, OnOpenInventoryPerformed, ref _inventoryEnabledByManager);
        UnbindAction(openSkillsAction, OnOpenSkillsPerformed, ref _skillsEnabledByManager);
        UnbindAction(openSystemAction, OnOpenSystemPerformed, ref _systemEnabledByManager);
    }

    private void BindAction(
        InputActionReference actionReference,
        Action<InputAction.CallbackContext> callback,
        ref bool enabledByManager)
    {
        InputAction action = actionReference != null ? actionReference.action : null;
        enabledByManager = false;
        if (action == null)
            return;

        action.performed += callback;
        if (!action.enabled)
        {
            action.Enable();
            enabledByManager = true;
        }
    }

    private static void UnbindAction(
        InputActionReference actionReference,
        Action<InputAction.CallbackContext> callback,
        ref bool enabledByManager)
    {
        InputAction action = actionReference != null ? actionReference.action : null;
        if (action == null)
            return;

        action.performed -= callback;
        if (enabledByManager && action.enabled)
            action.Disable();
        enabledByManager = false;
    }

    private void EnsureMenuHotkeyActionsEnabled()
    {
        EnsureActionEnabled(openInventoryAction, ref _inventoryEnabledByManager);
        EnsureActionEnabled(openSkillsAction, ref _skillsEnabledByManager);
        EnsureActionEnabled(openSystemAction, ref _systemEnabledByManager);
    }

    private static void EnsureActionEnabled(InputActionReference actionReference, ref bool enabledByManager)
    {
        InputAction action = actionReference != null ? actionReference.action : null;
        if (action == null || action.enabled)
            return;

        action.Enable();
        enabledByManager = true;
    }

    private void OnOpenInventoryPerformed(InputAction.CallbackContext _)
    {
        ToggleInGameMenuPage(inventoryPageId);
    }

    private void OnOpenSkillsPerformed(InputAction.CallbackContext _)
    {
        ToggleInGameMenuPage(skillsPageId);
    }

    private void OnOpenSystemPerformed(InputAction.CallbackContext _)
    {
        HandleSystemAction();
    }

    public void ToggleSettingsPanel()
    {
        if (IsSettingsPanelOpen)
        {
            CloseSettingsPanel();
            return;
        }

        OpenSettingsPanel();
    }

    public void OpenSettingsPanel()
    {
        if (_isGameplayContext && inGameMenu != null && !inGameMenu.IsOpen)
            inGameMenu.OpenMenuAtPageId(systemPageId);

        OpenSettingsPanelInternal();

        SyncHudVisibility(force: true);
    }

    public void CloseSettingsPanel()
    {
        CloseSettingsPanelInternal();
    }

    public bool IsSettingsPanelOpen
    {
        get
        {
            if (SettingsPanelController.IsPanelOpen)
                return true;
            return settingsPanelRoot != null && settingsPanelRoot.activeSelf;
        }
    }

    public void ApplySceneContext(string sceneName)
    {
        SceneUiRule rule = FindSceneRule(sceneName);

        bool gameplayContext = rule != null ? rule.gameplayContext : defaultGameplayContext;
        bool showMainMenu = rule != null ? rule.showMainMenuRoot : !gameplayContext;
        bool showHud = rule != null ? rule.showGameplayHudRoot : gameplayContext;
        bool closeInGameMenu = rule != null ? rule.closeInGameMenuWhenEnter : !gameplayContext;

        _isGameplayContext = gameplayContext;
        _sceneWantsHud = showHud;

        if (_isGameplayContext && inGameMenu == null)
            inGameMenu = FindObjectOfType<InGameMenuController>(true);

        SetRootActive(mainMenuRoot, showMainMenu);

        if (closeInGameMenu && inGameMenu != null && inGameMenu.IsOpen)
            inGameMenu.CloseMenu();

        if (!gameplayContext)
            CloseSettingsPanelInternal();

        SyncHudVisibility(force: true);
    }

    private void SyncHudVisibility(bool force)
    {
        if (gameplayHudRoot == null || !hideHudWhenMenuOpen)
        {
            SetRootActive(gameplayHudRoot, _sceneWantsHud);
            return;
        }

        bool menuOpen = inGameMenu != null && inGameMenu.IsOpen;
        if (!force && _lastMenuOpen == menuOpen)
            return;

        _lastMenuOpen = menuOpen;

        bool shouldShow = _sceneWantsHud && !menuOpen;
        if (gameplayHudRoot.activeSelf != shouldShow)
            gameplayHudRoot.SetActive(shouldShow);
    }

    private void ApplySavedBindings(GameSettingsService settings)
    {
        if (settings == null)
            return;

        InputActionAsset asset = ResolveInputActionAsset(
            openInventoryAction,
            openSkillsAction,
            openSystemAction);
        settings.ApplyInputBindingOverrides(asset);
    }

    private void ToggleInGameMenuPage(string pageId)
    {
        if (!_isGameplayContext)
            return;

        if (inGameMenu == null)
            inGameMenu = FindObjectOfType<InGameMenuController>(true);
        if (inGameMenu == null || string.IsNullOrWhiteSpace(pageId))
            return;

        bool isSamePageAlreadyOpen = inGameMenu.IsOpenAtPageId(pageId);
        if (isSamePageAlreadyOpen)
        {
            CloseSettingsPanel();
            inGameMenu.CloseMenu();
            SyncHudVisibility(force: true);
            return;
        }

        CloseSettingsPanel();
        inGameMenu.OpenMenuAtPageId(pageId);
        SyncHudVisibility(force: true);
    }

    private void HandleSystemAction()
    {
        if (!_isGameplayContext)
            return;

        if (systemActionClosesOpenUiFirst)
        {
            if (inventoryPageController == null)
                inventoryPageController = FindObjectOfType<InGameInventoryPageController>(true);

            if (inventoryPageController != null && inventoryPageController.TryHandleCancelAction())
                return;

            if (IsSettingsPanelOpen)
            {
                CloseSettingsPanel();
                SyncHudVisibility(force: true);
                return;
            }

            if (inGameMenu == null)
                inGameMenu = FindObjectOfType<InGameMenuController>(true);

            if (inGameMenu != null && inGameMenu.IsOpen)
            {
                inGameMenu.CloseMenu();
                SyncHudVisibility(force: true);
                return;
            }
        }

        ToggleInGameMenuPage(systemPageId);
    }

    private static InputActionAsset ResolveInputActionAsset(params InputActionReference[] refs)
    {
        if (refs == null)
            return null;

        for (int i = 0; i < refs.Length; i++)
        {
            InputActionReference actionRef = refs[i];
            InputAction action = actionRef != null ? actionRef.action : null;
            InputActionMap map = action != null ? action.actionMap : null;
            InputActionAsset asset = map != null ? map.asset : null;
            if (asset != null)
                return asset;
        }

        return null;
    }

    private SceneUiRule FindSceneRule(string sceneName)
    {
        if (string.IsNullOrWhiteSpace(sceneName) || sceneUiRules == null)
            return null;

        for (int i = 0; i < sceneUiRules.Length; i++)
        {
            SceneUiRule rule = sceneUiRules[i];
            if (rule == null || string.IsNullOrWhiteSpace(rule.sceneName))
                continue;

            if (string.Equals(rule.sceneName.Trim(), sceneName.Trim(), StringComparison.OrdinalIgnoreCase))
                return rule;
        }

        return null;
    }

    private static void SetRootActive(GameObject root, bool active)
    {
        if (root != null && root.activeSelf != active)
            root.SetActive(active);
    }

    private void OpenSettingsPanelInternal()
    {
        if (SettingsPanelController.Instance != null)
        {
            SettingsPanelController.OpenGlobal();
            return;
        }

        if (settingsPanelRoot != null && !settingsPanelRoot.activeSelf)
            settingsPanelRoot.SetActive(true);
    }

    private void CloseSettingsPanelInternal()
    {
        if (SettingsPanelController.Instance != null)
            SettingsPanelController.CloseGlobal();

        if (settingsPanelRoot != null && settingsPanelRoot.activeSelf)
            settingsPanelRoot.SetActive(false);
    }
}
