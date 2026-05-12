using System;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class MainMenuController : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private GameObject mainMenuRoot;
    [SerializeField] private GameObject saveSlotPageRoot;
    [SerializeField] private bool settingsAndMainMenuMutuallyExclusive = true;
    [SerializeField] private bool openSaveSlotsOnStartGame = true;

    [Header("Scene Scope")]
    [SerializeField] private bool restrictToMainMenuScene = true;
    [SerializeField] private string mainMenuSceneName = "MainMenu";

    public event Action StartGameRequested;
    public event Action<int> SaveSlotSelected;
    public event Action SaveSlotPageOpened;
    public event Action SaveSlotPageClosed;
    public event Action QuitGameRequested;

    private bool _lastSettingsOpen;
    private bool _saveSlotPageOpen;
    private bool _sceneAllowsMainMenuUi = true;

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
        GameLocalizationService.Instance.LanguageChanged += OnLanguageChanged;
        ApplyExplicitLocalizationBindings();
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (GameLocalizationService.HasInstance)
            GameLocalizationService.Instance.LanguageChanged -= OnLanguageChanged;
    }

    private void Start()
    {
        _ = GameSettingsService.Instance;
        SettingsPanelController.CloseGlobal();

        Time.timeScale = 1f;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        _saveSlotPageOpen = false;
        if (saveSlotPageRoot != null)
            saveSlotPageRoot.SetActive(false);

        UpdateSceneScope(SceneManager.GetActiveScene().name);
        RefreshRootVisibility(force: true);
        ApplyExplicitLocalizationBindings();
    }

    private void Update()
    {
        if (!settingsAndMainMenuMutuallyExclusive)
            return;

        bool settingsOpen = SettingsPanelController.IsPanelOpen;
        if (settingsOpen == _lastSettingsOpen)
            return;

        RefreshRootVisibility(force: false);
    }

    public void StartGame()
    {
        if (!_sceneAllowsMainMenuUi)
            return;

        if (openSaveSlotsOnStartGame && saveSlotPageRoot != null)
        {
            OpenSaveSlotPage();
            return;
        }

        HideAllMenuRoots();
        StartGameRequested?.Invoke();
    }

    public void OpenSaveSlotPage()
    {
        if (!_sceneAllowsMainMenuUi)
            return;
        if (_saveSlotPageOpen)
            return;

        _saveSlotPageOpen = true;
        RefreshRootVisibility(force: true);
        SaveSlotPageOpened?.Invoke();
    }

    public void CloseSaveSlotPage()
    {
        if (!_sceneAllowsMainMenuUi)
        {
            _saveSlotPageOpen = false;
            HideAllMenuRoots();
            return;
        }
        if (!_saveSlotPageOpen)
            return;

        _saveSlotPageOpen = false;
        RefreshRootVisibility(force: true);
        SaveSlotPageClosed?.Invoke();
    }

    public void BackFromSaveSlotPage()
    {
        CloseSaveSlotPage();
    }

    public void SelectSaveSlot(int slotIndex)
    {
        if (!_sceneAllowsMainMenuUi)
            return;

        bool wasOpen = _saveSlotPageOpen;
        _saveSlotPageOpen = false;
        HideAllMenuRoots();
        if (wasOpen)
            SaveSlotPageClosed?.Invoke();

        SaveSlotSelected?.Invoke(Mathf.Max(0, slotIndex));
    }

    public void OpenSettings()
    {
        SettingsPanelController.OpenGlobal();
        RefreshRootVisibility(force: true);
    }

    public void CloseSettings()
    {
        SettingsPanelController.CloseGlobal();
        RefreshRootVisibility(force: true);
    }

    public void ToggleSettings()
    {
        SettingsPanelController.ToggleGlobal();
        RefreshRootVisibility(force: true);
    }

    public void QuitGame()
    {
        QuitGameRequested?.Invoke();
    }

    private void RefreshRootVisibility(bool force)
    {
        bool settingsOpen = SettingsPanelController.IsPanelOpen;
        if (!force && settingsOpen == _lastSettingsOpen)
            return;

        _lastSettingsOpen = settingsOpen;

        bool shouldShowMainMenu = _sceneAllowsMainMenuUi && !settingsOpen && !_saveSlotPageOpen;
        bool shouldShowSaveSlots = _sceneAllowsMainMenuUi && _saveSlotPageOpen && !settingsOpen;

        if (mainMenuRoot != null && mainMenuRoot.activeSelf != shouldShowMainMenu)
            mainMenuRoot.SetActive(shouldShowMainMenu);
        if (saveSlotPageRoot != null && saveSlotPageRoot.activeSelf != shouldShowSaveSlots)
            saveSlotPageRoot.SetActive(shouldShowSaveSlots);

        ApplyExplicitLocalizationBindings();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode _)
    {
        UpdateSceneScope(scene.name);
        RefreshRootVisibility(force: true);
    }

    private void UpdateSceneScope(string sceneName)
    {
        if (!restrictToMainMenuScene)
        {
            _sceneAllowsMainMenuUi = true;
            return;
        }

        string target = string.IsNullOrWhiteSpace(mainMenuSceneName) ? "MainMenu" : mainMenuSceneName.Trim();
        _sceneAllowsMainMenuUi = string.Equals(sceneName, target, StringComparison.OrdinalIgnoreCase);

        if (_sceneAllowsMainMenuUi)
            return;

        _saveSlotPageOpen = false;
        HideAllMenuRoots();
    }

    private void HideAllMenuRoots()
    {
        if (mainMenuRoot != null && mainMenuRoot.activeSelf)
            mainMenuRoot.SetActive(false);
        if (saveSlotPageRoot != null && saveSlotPageRoot.activeSelf)
            saveSlotPageRoot.SetActive(false);
    }

    private void OnLanguageChanged(GameLanguage _)
    {
        ApplyExplicitLocalizationBindings();
    }

    private void ApplyExplicitLocalizationBindings()
    {
        ApplyNamedText(mainMenuRoot, "Start", ResolveLocalizedLabel("Start", "开始游戏"));
        ApplyNamedText(mainMenuRoot, "Option", ResolveLocalizedLabel("Option", "设置"));
        ApplyNamedText(mainMenuRoot, "Quit", ResolveLocalizedLabel("Quit", "退出游戏"));
    }

    private static void ApplyNamedText(GameObject root, string objectName, string localizedText)
    {
        TMP_Text target = FindTextUnderNamedObject(root, objectName);
        if (target == null)
            return;

        target.text = localizedText;
    }

    private static TMP_Text FindTextUnderNamedObject(GameObject root, string objectName)
    {
        if (root == null || string.IsNullOrWhiteSpace(objectName))
            return null;

        Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < transforms.Length; i++)
        {
            Transform candidate = transforms[i];
            if (candidate == null || !string.Equals(candidate.name, objectName, StringComparison.OrdinalIgnoreCase))
                continue;

            TMP_Text ownText = candidate.GetComponent<TMP_Text>();
            if (ownText != null)
                return ownText;

            TMP_Text childText = candidate.GetComponentInChildren<TMP_Text>(true);
            if (childText != null)
                return childText;
        }

        return null;
    }

    private static string ResolveLocalizedLabel(string english, string chinese)
    {
        return GameLocalizationService.Instance.CurrentLanguage == GameLanguage.SimplifiedChinese
            ? chinese
            : english;
    }
}
