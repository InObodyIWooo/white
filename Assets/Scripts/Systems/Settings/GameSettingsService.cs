using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public sealed class GameSettingsService : MonoBehaviour
{
    [Serializable]
    private sealed class GameSettingsData
    {
        public float masterVolume = 1f;
        public bool fullscreen = true;
        public string inputBindingOverridesJson = string.Empty;
        public int autoSaveIntervalMinutes;
        public string languageCode = string.Empty;
    }

    private const string SaveKey = "game.settings.v1";

    public static GameSettingsService Instance
    {
        get
        {
            if (_instance != null)
                return _instance;

            _instance = FindObjectOfType<GameSettingsService>();
            if (_instance != null)
                return _instance;

            GameObject go = new GameObject(nameof(GameSettingsService));
            _instance = go.AddComponent<GameSettingsService>();
            return _instance;
        }
    }

    public static bool HasInstance => _instance != null;

    public event Action SettingsChanged;
    public event Action<GameLanguage> LanguageChanged;

    public float MasterVolume => _data.masterVolume;
    public bool Fullscreen => _data.fullscreen;
    public string InputBindingOverridesJson => _data.inputBindingOverridesJson;
    public int AutoSaveIntervalMinutes => Mathf.Max(0, _data.autoSaveIntervalMinutes);
    public float AutoSaveIntervalSeconds => Mathf.Max(0f, AutoSaveIntervalMinutes * 60f);
    public string LanguageCode => ResolveLanguageCode();
    public GameLanguage Language => GameLanguageUtility.ParseOrDefault(_data.languageCode, GameLanguageUtility.GetDefaultLanguage());

    private static GameSettingsService _instance;
    private GameSettingsData _data = new GameSettingsData();

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);

        Load();
        ApplySettings();
        _ = GameLocalizationService.Instance;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy()
    {
        if (_instance == this)
            SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    public void SetMasterVolume(float value, bool saveImmediately = false)
    {
        _data.masterVolume = Mathf.Clamp01(value);
        ApplyMasterVolume();
        NotifyChanged(saveImmediately);
    }

    public void SetFullscreen(bool value, bool saveImmediately = false)
    {
        _data.fullscreen = value;
        ApplyFullscreen();
        NotifyChanged(saveImmediately);
    }

    public void SetAutoSaveIntervalMinutes(int minutes, bool saveImmediately = false)
    {
        int clamped = Mathf.Max(0, minutes);
        if (_data.autoSaveIntervalMinutes == clamped)
            return;

        _data.autoSaveIntervalMinutes = clamped;
        NotifyChanged(saveImmediately);
    }

    public void SetLanguage(GameLanguage language, bool saveImmediately = false)
    {
        string nextCode = GameLanguageUtility.ToCode(language);
        if (string.Equals(ResolveLanguageCode(), nextCode, StringComparison.Ordinal))
            return;

        _data.languageCode = nextCode;
        NotifyChanged(saveImmediately, languageChanged: true);
    }

    public void CaptureCurrentInputBindingOverrides(InputActionAsset actionAsset, bool saveImmediately = true)
    {
        if (actionAsset == null)
            return;

        _data.inputBindingOverridesJson = actionAsset.SaveBindingOverridesAsJson();
        NotifyChanged(saveImmediately);
    }

    public void ApplyInputBindingOverrides(InputActionAsset actionAsset)
    {
        if (actionAsset == null)
            return;

        actionAsset.RemoveAllBindingOverrides();
        if (!string.IsNullOrEmpty(_data.inputBindingOverridesJson))
            actionAsset.LoadBindingOverridesFromJson(_data.inputBindingOverridesJson);
    }

    public void ResetInputBindings(InputActionAsset actionAsset, bool saveImmediately = true)
    {
        if (actionAsset != null)
            actionAsset.RemoveAllBindingOverrides();

        _data.inputBindingOverridesJson = string.Empty;
        NotifyChanged(saveImmediately);
    }

    public void Save()
    {
        string json = JsonUtility.ToJson(_data);
        PlayerPrefs.SetString(SaveKey, json);
        PlayerPrefs.Save();
    }

    public void Load()
    {
        if (!PlayerPrefs.HasKey(SaveKey))
        {
            _data = new GameSettingsData();
            EnsureDataDefaults();
            return;
        }

        string json = PlayerPrefs.GetString(SaveKey, string.Empty);
        if (string.IsNullOrWhiteSpace(json))
        {
            _data = new GameSettingsData();
            EnsureDataDefaults();
            return;
        }

        GameSettingsData loaded = JsonUtility.FromJson<GameSettingsData>(json);
        _data = loaded ?? new GameSettingsData();
        EnsureDataDefaults();
    }

    public void ReloadAndApply()
    {
        GameLanguage previousLanguage = Language;
        Load();
        ApplySettings();
        SettingsChanged?.Invoke();
        if (previousLanguage != Language)
            LanguageChanged?.Invoke(Language);
    }

    private void ApplySettings()
    {
        ApplyMasterVolume();
        ApplyFullscreen();
    }

    private void ApplyMasterVolume()
    {
        if (AudioManager.Instance != null)
            AudioManager.Instance.SetMasterVolume(_data.masterVolume);
    }

    private void ApplyFullscreen()
    {
        Screen.fullScreen = _data.fullscreen;
    }

    private void NotifyChanged(bool saveImmediately, bool languageChanged = false)
    {
        if (saveImmediately)
            Save();
        SettingsChanged?.Invoke();
        if (languageChanged)
            LanguageChanged?.Invoke(Language);
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ApplySettings();
    }

    private void EnsureDataDefaults()
    {
        if (_data == null)
            _data = new GameSettingsData();

        _data.languageCode = ResolveLanguageCode();
    }

    private string ResolveLanguageCode()
    {
        if (!string.IsNullOrWhiteSpace(_data.languageCode))
            return GameLanguageUtility.ToCode(Language);

        _data.languageCode = GameLanguageUtility.ToCode(GameLanguageUtility.GetDefaultLanguage());
        return _data.languageCode;
    }
}
