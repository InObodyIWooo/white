using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public sealed class SettingsPanelController : MonoBehaviour
{
    [Serializable]
    private sealed class LanguageOptionToggle
    {
        [SerializeField] private GameLanguage language = GameLanguage.English;
        [SerializeField] private string displayLabel = string.Empty;
        [SerializeField] private GameObject optionToggleObject;

        [NonSerialized] private Toggle _toggleCache;
        [NonSerialized] private TMP_Text _labelTextCache;

        public GameLanguage Language => language;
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

    public static SettingsPanelController Instance
    {
        get => ResolveInstance();
        private set => _instance = value;
    }

    [Header("UI")]
    [SerializeField] private Slider masterVolumeSlider;
    [SerializeField] private Toggle fullscreenToggle;
    [SerializeField] private TMP_Text masterVolumeValueText;
    [SerializeField] private string masterVolumeFormat = "{0:0}%";

    [Header("Language Selector")]
    [SerializeField] private TMP_Text languageCurrentLabel;
    [SerializeField] private Toggle languageOpenToggle;
    [SerializeField] private GameObject languageOptionsPanel;
    [SerializeField] private ToggleGroup languageOptionsToggleGroup;
    [SerializeField] private LanguageOptionToggle[] languageOptions;
    [SerializeField] private bool closeLanguageOptionsPanelAfterSelect = true;

    [Header("Input Rebind Persistence")]
    [SerializeField] private InputActionAsset inputActionsAsset;

    [Header("Behavior")]
    [SerializeField] private bool closeAfterSave;
    [SerializeField] private bool persistentAcrossScenes = true;
    [SerializeField] private bool hidePanelOnAwake = true;

    private bool _suppressCallbacks;
    private bool _languageUiInitialized;
    private GameSettingsService _settings;
    private static SettingsPanelController _instance;

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        if (persistentAcrossScenes)
            DontDestroyOnLoad(gameObject);

        if (hidePanelOnAwake)
            gameObject.SetActive(false);

        _settings = GameSettingsService.Instance;
        InitializeLanguageSelector();
    }

    private void OnEnable()
    {
        _settings = GameSettingsService.Instance;
        if (_settings != null)
        {
            _settings.SettingsChanged += RefreshView;
            _settings.ApplyInputBindingOverrides(inputActionsAsset);
        }

        GameLocalizationService.Instance.LanguageChanged += OnLanguageChanged;
        GameLocalizationService.Instance.ApplyStaticBindings(gameObject, "global");
        InitializeLanguageSelector();
        RefreshView();
        SetLanguageOptionsPanelVisible(languageOpenToggle != null && languageOpenToggle.isOn);
    }

    private void OnDisable()
    {
        if (_settings != null)
            _settings.SettingsChanged -= RefreshView;
        if (GameLocalizationService.HasInstance)
            GameLocalizationService.Instance.LanguageChanged -= OnLanguageChanged;

        if (languageOpenToggle != null)
            languageOpenToggle.SetIsOnWithoutNotify(false);
        SetLanguageOptionsPanelVisible(false);
    }

    private void OnDestroy()
    {
        if (languageOpenToggle != null)
            languageOpenToggle.onValueChanged.RemoveListener(OnLanguageOpenToggleChanged);

        if (_instance == this)
            Instance = null;
    }

    public static bool IsPanelOpen
    {
        get
        {
            SettingsPanelController instance = ResolveInstance();
            return instance != null && instance.gameObject.activeSelf;
        }
    }

    public static void OpenGlobal()
    {
        SettingsPanelController instance = ResolveInstance();
        if (instance != null && !instance.gameObject.activeSelf)
            instance.gameObject.SetActive(true);
    }

    public static void CloseGlobal()
    {
        SettingsPanelController instance = ResolveInstance();
        if (instance != null && instance.gameObject.activeSelf)
            instance.RevertAndClose();
    }

    public static void ToggleGlobal()
    {
        SettingsPanelController instance = ResolveInstance();
        if (instance == null)
            return;

        bool next = !instance.gameObject.activeSelf;
        instance.gameObject.SetActive(next);
    }

    public void OnMasterVolumeChanged(float value)
    {
        if (_suppressCallbacks || _settings == null)
            return;

        _settings.SetMasterVolume(value, saveImmediately: false);
        UpdateMasterVolumeText(value);
    }

    public void OnFullscreenChanged(bool value)
    {
        if (_suppressCallbacks || _settings == null)
            return;

        _settings.SetFullscreen(value, saveImmediately: false);
    }

    public void OnLanguageOptionToggleChanged(int optionIndex, bool isOn)
    {
        if (_suppressCallbacks || !isOn)
            return;

        ApplyLanguageOptionByIndex(optionIndex, updateSetting: true, saveImmediately: false);

        if (closeLanguageOptionsPanelAfterSelect)
        {
            if (languageOpenToggle != null)
                languageOpenToggle.SetIsOnWithoutNotify(false);
            SetLanguageOptionsPanelVisible(false);
        }
    }

    public void OnLanguageOpenToggleChanged(bool isOn)
    {
        if (_suppressCallbacks)
            return;

        SetLanguageOptionsPanelVisible(isOn);
    }

    public void SaveSettings()
    {
        if (_settings == null)
            return;

        _settings.CaptureCurrentInputBindingOverrides(inputActionsAsset, saveImmediately: false);
        _settings.Save();
        if (closeAfterSave)
            gameObject.SetActive(false);
    }

    public void ResetInputBindings()
    {
        if (_settings == null)
            return;

        _settings.ResetInputBindings(inputActionsAsset, saveImmediately: false);
        _settings.ApplyInputBindingOverrides(inputActionsAsset);
    }

    public void RevertAndClose()
    {
        if (_settings != null)
        {
            _settings.ReloadAndApply();
            _settings.ApplyInputBindingOverrides(inputActionsAsset);
        }

        gameObject.SetActive(false);
    }

    public void ClosePanel()
    {
        RevertAndClose();
    }

    private void RefreshView()
    {
        if (_settings == null)
            return;

        _suppressCallbacks = true;

        if (masterVolumeSlider != null)
            masterVolumeSlider.value = _settings.MasterVolume;
        if (fullscreenToggle != null)
            fullscreenToggle.isOn = _settings.Fullscreen;
        UpdateMasterVolumeText(_settings.MasterVolume);
        RefreshLanguageSelectorFromSettings();
        ApplyExplicitLocalizationBindings();

        _suppressCallbacks = false;
    }

    private void UpdateMasterVolumeText(float value)
    {
        if (masterVolumeValueText == null)
            return;

        float percent = Mathf.Clamp01(value) * 100f;
        masterVolumeValueText.text = string.Format(masterVolumeFormat, percent);
    }

    private void InitializeLanguageSelector()
    {
        if (_languageUiInitialized)
            return;

        _languageUiInitialized = true;

        if (languageOpenToggle != null)
        {
            languageOpenToggle.onValueChanged.RemoveListener(OnLanguageOpenToggleChanged);
            languageOpenToggle.onValueChanged.AddListener(OnLanguageOpenToggleChanged);
        }

        if (languageOptionsToggleGroup != null)
            languageOptionsToggleGroup.allowSwitchOff = false;

        if (languageOptions == null || languageOptions.Length == 0)
            return;

        for (int i = 0; i < languageOptions.Length; i++)
        {
            LanguageOptionToggle option = languageOptions[i];
            Toggle optionToggle = option != null ? option.ResolveToggle() : null;
            if (optionToggle == null)
                continue;

            SyncLanguageOptionLabel(option);

            if (languageOptionsToggleGroup != null)
                optionToggle.group = languageOptionsToggleGroup;

            int capturedIndex = i;
            optionToggle.onValueChanged.AddListener(isOn => OnLanguageOptionToggleChanged(capturedIndex, isOn));
        }
    }

    private void RefreshLanguageSelectorFromSettings()
    {
        GameLanguage currentLanguage = _settings != null ? _settings.Language : GameLanguageUtility.GetDefaultLanguage();

        if (languageOptions != null)
        {
            for (int i = 0; i < languageOptions.Length; i++)
                SyncLanguageOptionLabel(languageOptions[i]);
        }

        if (languageCurrentLabel != null)
            languageCurrentLabel.text = BuildLanguageCurrentLabel(currentLanguage);

        if (languageOptions == null || languageOptions.Length == 0)
            return;

        int optionIndex = ResolveLanguageOptionIndex(currentLanguage);
        ApplyLanguageOptionByIndex(optionIndex, updateSetting: false, saveImmediately: false);
    }

    private void ApplyLanguageOptionByIndex(int optionIndex, bool updateSetting, bool saveImmediately)
    {
        if (languageOptions == null || languageOptions.Length == 0)
            return;

        int clamped = Mathf.Clamp(optionIndex, 0, languageOptions.Length - 1);
        LanguageOptionToggle selectedOption = languageOptions[clamped];
        GameLanguage selectedLanguage = selectedOption != null ? selectedOption.Language : GameLanguageUtility.GetDefaultLanguage();

        _suppressCallbacks = true;
        for (int i = 0; i < languageOptions.Length; i++)
        {
            LanguageOptionToggle option = languageOptions[i];
            Toggle optionToggle = option != null ? option.ResolveToggle() : null;
            if (optionToggle == null)
                continue;

            optionToggle.SetIsOnWithoutNotify(i == clamped);
        }
        _suppressCallbacks = false;

        if (updateSetting && _settings != null && _settings.Language != selectedLanguage)
            _settings.SetLanguage(selectedLanguage, saveImmediately);

        if (languageCurrentLabel != null)
            languageCurrentLabel.text = BuildLanguageCurrentLabel(selectedLanguage);
    }

    private int ResolveLanguageOptionIndex(GameLanguage language)
    {
        if (languageOptions == null || languageOptions.Length == 0)
            return 0;

        for (int i = 0; i < languageOptions.Length; i++)
        {
            LanguageOptionToggle option = languageOptions[i];
            if (option != null && option.Language == language)
                return i;
        }

        return 0;
    }

    private void SetLanguageOptionsPanelVisible(bool visible)
    {
        if (languageOptionsPanel == null)
            return;

        if (languageOptionsPanel.activeSelf != visible)
            languageOptionsPanel.SetActive(visible);
    }

    private void SyncLanguageOptionLabel(LanguageOptionToggle option)
    {
        if (option == null)
            return;

        TMP_Text labelText = option.ResolveLabelText();
        if (labelText == null)
            return;

        labelText.text = BuildLanguageOptionLabel(option);
    }

    private string BuildLanguageCurrentLabel(GameLanguage language)
    {
        return GameLocalizationService.Instance.GetLanguageDisplayName(language);
    }

    private string BuildLanguageOptionLabel(LanguageOptionToggle option)
    {
        if (option == null)
            return string.Empty;

        string fallback = string.IsNullOrWhiteSpace(option.DisplayLabel)
            ? option.Language.ToString()
            : option.DisplayLabel;
        return GameLocalizationService.Instance.GetLanguageDisplayName(option.Language) ?? fallback;
    }

    private void ApplyExplicitLocalizationBindings()
    {
        ApplyNamedText("Volume", "settings.master_volume", "Volume", "音量");
        ApplyNamedText("FullScreen", "settings.fullscreen", "FullScreen", "全屏");
        ApplyNamedText("Save", "settings.save", "Save", "保存");
        ApplyNamedText("Reset", "settings.reset", "Reset", "重置");
        ApplyNamedText("Back", "common.back", "Back", "返回");
    }

    private void ApplyNamedText(string objectName, string localizationKey, string englishFallback, string chineseFallback)
    {
        TMP_Text target = FindTextUnderNamedObject(objectName);
        if (target == null)
            return;

        string fallback = ResolveLocalizedFallback(englishFallback, chineseFallback);
        target.text = GameLocalizationService.Instance.Get(localizationKey, fallback);
    }

    private TMP_Text FindTextUnderNamedObject(string objectName)
    {
        if (string.IsNullOrWhiteSpace(objectName))
            return null;

        Transform[] transforms = GetComponentsInChildren<Transform>(true);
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

    private void OnLanguageChanged(GameLanguage _)
    {
        RefreshView();
    }

    private static string ResolveLocalizedFallback(string englishFallback, string chineseFallback)
    {
        return GameLocalizationService.Instance.CurrentLanguage == GameLanguage.SimplifiedChinese
            ? chineseFallback
            : englishFallback;
    }

    private static SettingsPanelController ResolveInstance()
    {
        if (_instance != null)
            return _instance;

        _instance = FindObjectOfType<SettingsPanelController>(true);
        return _instance;
    }
}
