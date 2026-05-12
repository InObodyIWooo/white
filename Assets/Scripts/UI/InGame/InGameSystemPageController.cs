using System;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class InGameSystemPageController : MonoBehaviour
{
    [Serializable]
    private sealed class AutoSaveOptionToggle
    {
        [SerializeField, Min(0)] private int minutes;
        [SerializeField] private string displayLabel = string.Empty;
        [SerializeField] private GameObject optionToggleObject;

        [NonSerialized] private Toggle _toggleCache;
        [NonSerialized] private TMP_Text _labelTextCache;

        public int Minutes => minutes;
        public string DisplayLabel => displayLabel;

        public Toggle ResolveToggle()
        {
            if (_toggleCache != null)
                return _toggleCache;
            if (optionToggleObject == null)
                return null;

            _toggleCache = optionToggleObject.GetComponent<Toggle>();
            return _toggleCache;
        }

        public TMP_Text ResolveLabelText()
        {
            if (_labelTextCache != null)
                return _labelTextCache;

            Toggle toggle = ResolveToggle();
            if (toggle == null)
                return null;

            _labelTextCache = toggle.GetComponentInChildren<TMP_Text>(true);
            return _labelTextCache;
        }
    }

    [Header("References")]
    [SerializeField] private InGameMenuController inGameMenu;

    [Header("Auto Save Selector")]
    [SerializeField] private TMP_Text autoSaveCurrentLabel;
    [SerializeField] private Toggle autoSaveOpenToggle;
    [SerializeField] private GameObject autoSaveOptionsPanel;
    [SerializeField] private ToggleGroup autoSaveOptionsToggleGroup;
    [SerializeField] private AutoSaveOptionToggle[] autoSaveOptions;
    [SerializeField] private string autoSaveDisabledLabel = "Disabled";
    [SerializeField] private string autoSaveMinutesLabelFormat = "{0} min";
    [SerializeField] private bool closeOptionsPanelAfterSelect = true;

    [Header("Scene Flow")]
    [SerializeField] private string fallbackMainMenuSceneName = "MainMenu";
    [SerializeField] private bool closeMenuBeforeSceneLeave = true;

    private GameSessionManager _gameSessionManager;
    private SceneFlowManager _sceneFlowManager;
    private GlobalUIManager _globalUiManager;
    private GameSettingsService _settingsService;
    private bool _autoSaveUiInitialized;
    private bool _suppressAutoSaveCallbacks;

    private void Awake()
    {
        if (inGameMenu == null)
            inGameMenu = GetComponentInParent<InGameMenuController>(true);

        InitializeAutoSaveSelector();
    }

    private void OnEnable()
    {
        GameLocalizationService.Instance.ApplyStaticBindings(gameObject, "global");
        InitializeAutoSaveSelector();
        RefreshAutoSaveSelectorFromSettings();
        ApplyExplicitLocalizationBindings();
        SetAutoSaveOptionsPanelVisible(autoSaveOpenToggle != null && autoSaveOpenToggle.isOn);

        GameSettingsService settings = ResolveSettingsService();
        if (settings != null)
            settings.SettingsChanged += RefreshAutoSaveSelectorFromSettings;

        GameLocalizationService.Instance.LanguageChanged += OnLanguageChanged;
    }

    private void OnDisable()
    {
        GameSettingsService settings = ResolveSettingsService();
        if (settings != null)
            settings.SettingsChanged -= RefreshAutoSaveSelectorFromSettings;

        if (GameLocalizationService.HasInstance)
            GameLocalizationService.Instance.LanguageChanged -= OnLanguageChanged;

        if (autoSaveOpenToggle != null)
            autoSaveOpenToggle.SetIsOnWithoutNotify(false);
        SetAutoSaveOptionsPanelVisible(false);
    }

    private void OnDestroy()
    {
        if (autoSaveOpenToggle != null)
            autoSaveOpenToggle.onValueChanged.RemoveListener(OnAutoSaveOpenToggleChanged);
    }

    public void SaveGame()
    {
        GameSessionManager session = ResolveGameSessionManager();
        if (session == null)
        {
            Debug.LogWarning("[InGameSystemPage] Save failed: GameSessionManager not found.");
            return;
        }

        if (!session.SaveCurrentGame())
            Debug.LogWarning("[InGameSystemPage] Save skipped (player missing or tutorial not completed).");
    }

    public void SaveAndQuitGame()
    {
        SaveGame();
        QuitGame();
    }

    public void SaveAndReturnToMainMenu()
    {
        SaveGame();
        ReturnToMainMenu();
    }

    public void ReturnToMainMenu()
    {
        PrepareForSceneLeave();

        SceneFlowManager flow = ResolveSceneFlowManager();
        if (flow != null)
        {
            flow.LoadMainMenu();
            return;
        }

        if (!string.IsNullOrWhiteSpace(fallbackMainMenuSceneName))
            SceneManager.LoadScene(fallbackMainMenuSceneName);
    }

    public void QuitGame()
    {
        PrepareForSceneLeave();

        SceneFlowManager flow = ResolveSceneFlowManager();
        if (flow != null)
        {
            flow.QuitGame();
            return;
        }

        Application.Quit();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }

    public void OpenSettingsPanel()
    {
        GlobalUIManager ui = ResolveGlobalUiManager();
        if (ui != null)
        {
            ui.OpenSettingsPanel();
            return;
        }

        SettingsPanelController.OpenGlobal();
    }

    public void OnAutoSaveOptionToggleChanged(int optionIndex, bool isOn)
    {
        if (_suppressAutoSaveCallbacks || !isOn)
            return;

        ApplyAutoSaveOptionByIndex(optionIndex, updateSetting: true, saveImmediately: true);

        if (closeOptionsPanelAfterSelect)
        {
            if (autoSaveOpenToggle != null)
                autoSaveOpenToggle.SetIsOnWithoutNotify(false);
            SetAutoSaveOptionsPanelVisible(false);
        }
    }

    public void OnAutoSaveOpenToggleChanged(bool isOn)
    {
        SetAutoSaveOptionsPanelVisible(isOn);
    }

    private void ApplyAutoSaveOptionByIndex(int optionIndex, bool updateSetting, bool saveImmediately)
    {
        if (autoSaveOptions == null || autoSaveOptions.Length == 0)
            return;

        int clamped = Mathf.Clamp(optionIndex, 0, autoSaveOptions.Length - 1);
        AutoSaveOptionToggle selectedOption = autoSaveOptions[clamped];
        int selectedMinutes = Mathf.Max(0, selectedOption != null ? selectedOption.Minutes : 0);

        _suppressAutoSaveCallbacks = true;
        for (int i = 0; i < autoSaveOptions.Length; i++)
        {
            AutoSaveOptionToggle option = autoSaveOptions[i];
            Toggle optionToggle = option != null ? option.ResolveToggle() : null;
            if (optionToggle == null)
                continue;

            bool selected = i == clamped;
            optionToggle.SetIsOnWithoutNotify(selected);
        }
        _suppressAutoSaveCallbacks = false;

        if (autoSaveCurrentLabel != null)
            autoSaveCurrentLabel.text = BuildOptionLabel(selectedOption, selectedMinutes);

        GameSettingsService settings = ResolveSettingsService();
        if (updateSetting && settings != null && settings.AutoSaveIntervalMinutes != selectedMinutes)
            settings.SetAutoSaveIntervalMinutes(selectedMinutes, saveImmediately);
    }

    private void RefreshAutoSaveSelectorFromSettings()
    {
        if (autoSaveOptions == null || autoSaveOptions.Length == 0)
            return;

        for (int i = 0; i < autoSaveOptions.Length; i++)
            SyncOptionToggleLabel(autoSaveOptions[i]);

        GameSettingsService settings = ResolveSettingsService();
        int targetMinutes = settings != null ? settings.AutoSaveIntervalMinutes : 0;
        int optionIndex = ResolveClosestOptionIndex(targetMinutes);
        ApplyAutoSaveOptionByIndex(optionIndex, updateSetting: false, saveImmediately: false);
    }

    private void PrepareForSceneLeave()
    {
        if (closeMenuBeforeSceneLeave && inGameMenu != null && inGameMenu.IsOpen)
            inGameMenu.CloseMenu();
        else
            Time.timeScale = 1f;
    }

    private SceneFlowManager ResolveSceneFlowManager()
    {
        if (_sceneFlowManager != null)
            return _sceneFlowManager;

        _sceneFlowManager = AppManager.ResolveSceneFlowManager();
        if (_sceneFlowManager != null)
            return _sceneFlowManager;

        _sceneFlowManager = FindObjectOfType<SceneFlowManager>(true);
        return _sceneFlowManager;
    }

    private GameSessionManager ResolveGameSessionManager()
    {
        if (_gameSessionManager != null)
            return _gameSessionManager;

        _gameSessionManager = AppManager.ResolveGameSessionManager();
        if (_gameSessionManager != null)
            return _gameSessionManager;

        _gameSessionManager = FindObjectOfType<GameSessionManager>(true);
        return _gameSessionManager;
    }

    private GlobalUIManager ResolveGlobalUiManager()
    {
        if (_globalUiManager != null)
            return _globalUiManager;

        _globalUiManager = AppManager.Instance != null ? AppManager.Instance.Ui : null;
        if (_globalUiManager != null)
            return _globalUiManager;

        _globalUiManager = FindObjectOfType<GlobalUIManager>(true);
        return _globalUiManager;
    }

    private GameSettingsService ResolveSettingsService()
    {
        if (_settingsService != null)
            return _settingsService;

        _settingsService = AppManager.Instance != null ? AppManager.Instance.Settings : null;
        if (_settingsService != null)
            return _settingsService;

        _settingsService = GameSettingsService.Instance;
        return _settingsService;
    }

    private void InitializeAutoSaveSelector()
    {
        if (_autoSaveUiInitialized)
            return;

        _autoSaveUiInitialized = true;

        if (autoSaveOpenToggle != null)
        {
            autoSaveOpenToggle.onValueChanged.RemoveListener(OnAutoSaveOpenToggleChanged);
            autoSaveOpenToggle.onValueChanged.AddListener(OnAutoSaveOpenToggleChanged);
        }

        if (autoSaveOptionsToggleGroup != null)
            autoSaveOptionsToggleGroup.allowSwitchOff = false;

        if (autoSaveOptions == null || autoSaveOptions.Length == 0)
        {
            Debug.LogWarning("[InGameSystemPage] Auto save options are not configured.", this);
            return;
        }

        for (int i = 0; i < autoSaveOptions.Length; i++)
        {
            AutoSaveOptionToggle option = autoSaveOptions[i];
            Toggle optionToggle = option != null ? option.ResolveToggle() : null;
            if (optionToggle == null)
                continue;

            SyncOptionToggleLabel(option);

            if (autoSaveOptionsToggleGroup != null)
                optionToggle.group = autoSaveOptionsToggleGroup;

            int capturedIndex = i;
            optionToggle.onValueChanged.AddListener(isOn => OnAutoSaveOptionToggleChanged(capturedIndex, isOn));
        }
    }

    private void SetAutoSaveOptionsPanelVisible(bool visible)
    {
        if (autoSaveOptionsPanel == null)
            return;

        if (autoSaveOptionsPanel.activeSelf != visible)
            autoSaveOptionsPanel.SetActive(visible);
    }

    private int ResolveClosestOptionIndex(int minutes)
    {
        if (autoSaveOptions == null || autoSaveOptions.Length == 0)
            return 0;

        int target = Mathf.Max(0, minutes);
        int bestIndex = 0;
        int bestDistance = int.MaxValue;
        for (int i = 0; i < autoSaveOptions.Length; i++)
        {
            AutoSaveOptionToggle option = autoSaveOptions[i];
            int value = Mathf.Max(0, option != null ? option.Minutes : 0);
            int distance = Mathf.Abs(value - target);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestIndex = i;
            }
        }

        return bestIndex;
    }

    private string BuildOptionLabel(AutoSaveOptionToggle option, int minutes)
    {
        if (minutes <= 0)
            return GameLocalizationService.Instance.Get("system.disabled", autoSaveDisabledLabel);
        return GameLocalizationService.Instance.Format("system.minutes_format", autoSaveMinutesLabelFormat, minutes);
    }

    private void SyncOptionToggleLabel(AutoSaveOptionToggle option)
    {
        if (option == null)
            return;

        int minutes = Mathf.Max(0, option.Minutes);
        string label = BuildOptionLabel(option, minutes);

        TMP_Text labelText = option.ResolveLabelText();

        if (labelText != null)
            labelText.text = label;
    }

    private void OnLanguageChanged(GameLanguage _)
    {
        RefreshAutoSaveSelectorFromSettings();
        ApplyExplicitLocalizationBindings();
    }

    private void ApplyExplicitLocalizationBindings()
    {
        Button[] buttons = GetComponentsInChildren<Button>(true);
        for (int i = 0; i < buttons.Length; i++)
        {
            Button button = buttons[i];
            if (button == null || !TryResolveSystemButtonLabel(button, out string localizedText))
                continue;

            TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
                label.text = localizedText;
        }
    }

    private bool TryResolveSystemButtonLabel(Button button, out string localizedText)
    {
        localizedText = string.Empty;
        if (button == null)
            return false;

        int eventCount = button.onClick != null ? button.onClick.GetPersistentEventCount() : 0;
        for (int i = 0; i < eventCount; i++)
        {
            string methodName = button.onClick.GetPersistentMethodName(i);
            if (string.IsNullOrWhiteSpace(methodName))
                continue;

            if (TryMapMethodToLocalizedLabel(methodName.Trim(), out localizedText))
                return true;
        }

        return false;
    }

    private bool TryMapMethodToLocalizedLabel(string methodName, out string localizedText)
    {
        switch (methodName)
        {
            case "SaveGame":
                localizedText = LocalizeWithFallback("settings.save", "Save", "保存");
                return true;
            case "OpenSettingsPanel":
                localizedText = LocalizeWithFallback("main_menu.settings", "Settings", "设置");
                return true;
            case "ReturnToMainMenu":
                localizedText = LocalizeWithFallback("main_menu.return_main_menu", "Return to Main Menu", "返回主菜单");
                return true;
            case "SaveAndQuitGame":
                localizedText = LocalizeWithFallback("system.save_and_quit", "Save & Quit", "保存并退出");
                return true;
            case "SaveAndReturnToMainMenu":
                localizedText = LocalizeWithFallback("system.save_and_return_main_menu", "Save & Return", "保存并返回主菜单");
                return true;
            case "QuitGame":
                localizedText = LocalizeWithFallback("main_menu.quit", "Quit Game", "退出游戏");
                return true;
            default:
                localizedText = string.Empty;
                return false;
        }
    }

    private static string LocalizeWithFallback(string key, string englishFallback, string chineseFallback)
    {
        string fallback = GameLocalizationService.Instance.CurrentLanguage == GameLanguage.SimplifiedChinese
            ? chineseFallback
            : englishFallback;
        return GameLocalizationService.Instance.Get(key, fallback);
    }
}
