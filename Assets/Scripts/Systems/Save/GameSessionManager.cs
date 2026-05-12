using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class GameSessionManager : MonoBehaviour
{
    [Header("New Game Flow")]
    [SerializeField] private string tutorialSceneName = "Tutorial";
    [SerializeField] private string tutorialStartSpawnPointId = "tutorial_start";
    [SerializeField] private string villageSceneName = "NoviceVillage";
    [SerializeField] private string villageStartSpawnPointId = "village_entry";

    [Header("Auto Save")]
    [SerializeField] private bool enableAutoSave = true;
    [SerializeField, Min(1f)] private float minAutoSaveIntervalSeconds = 30f;

    [Header("Play Time")]
    [SerializeField, Min(0.5f)] private float playTimeFlushIntervalSeconds = 5f;
    [SerializeField, Min(1)] private int playerLookupFrameInterval = 20;
    [SerializeField] private bool requirePlayerForPlayTime = false;
    [SerializeField] private string mainMenuSceneName = "MainMenu";

    public static GameSessionManager Instance
    {
        get
        {
            if (_instance != null)
                return _instance;

            _instance = FindObjectOfType<GameSessionManager>(true);
            if (_instance != null)
                return _instance;

            GameObject go = new GameObject(nameof(GameSessionManager));
            _instance = go.AddComponent<GameSessionManager>();
            return _instance;
        }
    }

    public static bool HasInstance => _instance != null;

    private bool _hasPendingSpawnRequest;
    private string _pendingSpawnPointId = string.Empty;
    private Vector3 _pendingFallbackPosition;
    private bool _pendingHasFallbackPosition;
    private SceneFlowManager _sceneFlowManager;
    private GameSaveService _gameSaveService;
    private GameSettingsService _settingsService;
    private float _autoSaveTimer;
    private float _pendingPlaySeconds;
    private float _playTimeFlushTimer;
    private PlayerController _runtimePlayer;
    private int _playerLookupFrameCounter;

    private static GameSessionManager _instance;

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy()
    {
        FlushPendingPlayTime(saveImmediately: true);
        SceneManager.sceneLoaded -= OnSceneLoaded;

        if (_instance == this)
            _instance = null;
    }

    private void Update()
    {
        TickPlayTime();
        TickAutoSave();
    }

    public void StartGameFromMainMenu(int slotIndex)
    {
        GameSaveService gameSaveService = ResolveGameSaveService();
        if (gameSaveService != null)
            gameSaveService.SelectSlot(slotIndex);

        StartGameFromMainMenu();
    }

    public void StartGameFromMainMenu()
    {
        GameSaveService gameSaveService = ResolveGameSaveService();
        ResetRuntimePlayTracking();

        if (gameSaveService != null && gameSaveService.TryGetSavedLocation(out string sceneName, out string spawnPointId, out Vector3 pos, out bool hasPos))
        {
            SetPendingSpawn(spawnPointId, pos, hasPos);
            LoadScene(sceneName);
            return;
        }

        StartNewGame();
    }

    public void StartNewGame()
    {
        GameSaveService gameSaveService = ResolveGameSaveService();
        ResetRuntimePlayTracking();

        gameSaveService.BeginNewGame(tutorialSceneName, tutorialStartSpawnPointId);
        SetPendingSpawn(tutorialStartSpawnPointId, Vector3.zero, false);
        LoadScene(tutorialSceneName);
    }

    public void CompleteTutorialAndEnterVillage()
    {
        GameSaveService gameSaveService = ResolveGameSaveService();

        gameSaveService.MarkTutorialCompleted(villageSceneName, villageStartSpawnPointId);
        SetPendingSpawn(villageStartSpawnPointId, Vector3.zero, false);
        LoadScene(villageSceneName);
    }

    public void SaveCheckpoint(string spawnPointId, Vector3 playerWorldPosition)
    {
        SaveCurrentLocationInternal(spawnPointId, playerWorldPosition, hasFallbackPosition: true);
    }

    public bool SaveCurrentGame()
    {
        return SaveCurrentGameInternal(logWhenMissingPlayer: true);
    }

    public bool TryConsumePendingSpawn(out string spawnPointId, out Vector3 fallbackPosition, out bool hasFallbackPosition)
    {
        spawnPointId = _pendingSpawnPointId;
        fallbackPosition = _pendingFallbackPosition;
        hasFallbackPosition = _pendingHasFallbackPosition;

        if (!_hasPendingSpawnRequest)
            return false;

        _hasPendingSpawnRequest = false;
        _pendingSpawnPointId = string.Empty;
        _pendingFallbackPosition = Vector3.zero;
        _pendingHasFallbackPosition = false;
        return true;
    }

    public bool TryPeekPendingSpawn(out string spawnPointId, out Vector3 fallbackPosition, out bool hasFallbackPosition)
    {
        spawnPointId = _pendingSpawnPointId;
        fallbackPosition = _pendingFallbackPosition;
        hasFallbackPosition = _pendingHasFallbackPosition;
        return _hasPendingSpawnRequest;
    }

    public void SetPendingSpawn(string spawnPointId, Vector3 fallbackPosition, bool hasFallbackPosition)
    {
        _hasPendingSpawnRequest = true;
        _pendingSpawnPointId = spawnPointId ?? string.Empty;
        _pendingFallbackPosition = fallbackPosition;
        _pendingHasFallbackPosition = hasFallbackPosition;
    }

    private void LoadScene(string sceneName)
    {
        SceneFlowManager sceneFlowManager = ResolveSceneFlowManager();

        if (sceneFlowManager != null)
        {
            sceneFlowManager.LoadScene(sceneName);
            return;
        }

        SceneManager.LoadScene(sceneName);
    }

    private void TickAutoSave()
    {
        if (!enableAutoSave)
            return;

        GameSettingsService settingsService = ResolveSettingsService();
        if (settingsService == null)
            return;

        float configuredSeconds = settingsService.AutoSaveIntervalSeconds;
        if (configuredSeconds <= 0f)
        {
            _autoSaveTimer = 0f;
            return;
        }

        float interval = Mathf.Max(minAutoSaveIntervalSeconds, configuredSeconds);
        _autoSaveTimer += Time.deltaTime;
        if (_autoSaveTimer < interval)
            return;

        _autoSaveTimer = 0f;
        SaveCurrentGameInternal(logWhenMissingPlayer: false);
    }

    private void TickPlayTime()
    {
        GameSaveService gameSaveService = ResolveGameSaveService();
        if (gameSaveService == null || !gameSaveService.HasGameSave)
            return;

        if (!ShouldTrackPlayTimeInCurrentScene())
            return;

        if (requirePlayerForPlayTime && ResolveRuntimePlayer() == null)
            return;

        float delta = Time.deltaTime;
        if (delta <= 0f)
            return;

        _pendingPlaySeconds += delta;
        _playTimeFlushTimer += delta;

        if (_playTimeFlushTimer < Mathf.Max(0.5f, playTimeFlushIntervalSeconds))
            return;

        FlushPendingPlayTime(saveImmediately: true);
    }

    private bool ShouldTrackPlayTimeInCurrentScene()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        if (!activeScene.IsValid())
            return false;

        string currentSceneName = activeScene.name;
        if (string.IsNullOrWhiteSpace(currentSceneName))
            return false;

        string resolvedMainMenuScene = ResolveMainMenuSceneName();
        return !string.Equals(
            currentSceneName.Trim(),
            resolvedMainMenuScene.Trim(),
            System.StringComparison.OrdinalIgnoreCase);
    }

    private string ResolveMainMenuSceneName()
    {
        SceneFlowManager flow = ResolveSceneFlowManager();
        if (flow != null && !string.IsNullOrWhiteSpace(flow.MainMenuSceneName))
            return flow.MainMenuSceneName;

        if (!string.IsNullOrWhiteSpace(mainMenuSceneName))
            return mainMenuSceneName;

        return "MainMenu";
    }

    private PlayerController ResolveRuntimePlayer()
    {
        if (_runtimePlayer != null)
            return _runtimePlayer;

        _playerLookupFrameCounter++;
        if (_playerLookupFrameCounter < Mathf.Max(1, playerLookupFrameInterval))
            return null;

        _playerLookupFrameCounter = 0;
        _runtimePlayer = FindObjectOfType<PlayerController>();
        return _runtimePlayer;
    }

    private void ResetRuntimePlayTracking()
    {
        _pendingPlaySeconds = 0f;
        _playTimeFlushTimer = 0f;
        _runtimePlayer = null;
        _playerLookupFrameCounter = Mathf.Max(1, playerLookupFrameInterval);
    }

    private void FlushPendingPlayTime(bool saveImmediately)
    {
        if (_pendingPlaySeconds <= 0f)
        {
            _playTimeFlushTimer = 0f;
            return;
        }

        GameSaveService gameSaveService = ResolveGameSaveService();
        if (gameSaveService == null)
            return;

        gameSaveService.AddPlayTimeToSelectedSlot(_pendingPlaySeconds, saveImmediately);
        _pendingPlaySeconds = 0f;
        _playTimeFlushTimer = 0f;
    }

    private bool SaveCurrentGameInternal(bool logWhenMissingPlayer)
    {
        PlayerController player = FindObjectOfType<PlayerController>();
        if (player == null)
        {
            if (logWhenMissingPlayer)
                Debug.LogWarning("[GameSession] Save failed: PlayerController not found.");
            return false;
        }

        return SaveCurrentLocationInternal(
            spawnPointId: string.Empty,
            playerWorldPosition: player.transform.position,
            hasFallbackPosition: true);
    }

    private bool SaveCurrentLocationInternal(string spawnPointId, Vector3 playerWorldPosition, bool hasFallbackPosition)
    {
        GameSaveService gameSaveService = ResolveGameSaveService();
        if (gameSaveService == null)
            return false;
        if (!gameSaveService.TutorialCompleted)
            return false;

        FlushPendingPlayTime(saveImmediately: false);

        string sceneName = SceneManager.GetActiveScene().name;
        gameSaveService.SaveCurrentLocation(sceneName, spawnPointId, playerWorldPosition, hasFallbackPosition);
        SetPendingSpawn(spawnPointId, playerWorldPosition, hasFallbackPosition);
        _autoSaveTimer = 0f;
        return true;
    }

    private void OnSceneLoaded(Scene _, LoadSceneMode __)
    {
        _autoSaveTimer = 0f;
        FlushPendingPlayTime(saveImmediately: true);
        _runtimePlayer = null;
        _playerLookupFrameCounter = Mathf.Max(1, playerLookupFrameInterval);
    }

    private GameSaveService ResolveGameSaveService()
    {
        if (_gameSaveService != null)
            return _gameSaveService;

        _gameSaveService = AppManager.ResolveGameSaveService();
        if (_gameSaveService != null)
            return _gameSaveService;

        _gameSaveService = GameSaveService.Instance;
        return _gameSaveService;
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
}
