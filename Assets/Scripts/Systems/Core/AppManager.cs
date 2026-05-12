using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(-1000)]
public sealed class AppManager : MonoBehaviour
{
    public static AppManager Instance { get; private set; }
    public static event System.Action<Scene, LoadSceneMode> SceneLoaded;

    [Header("Core Managers")]
    [SerializeField] private SceneFlowManager sceneFlowManager;
    [SerializeField] private GlobalUIManager globalUiManager;
    [SerializeField] private GameObject cameraRigRoot;
    [SerializeField] private Camera mainCamera;
    [SerializeField] private GameSettingsService settingsService;
    [SerializeField] private GameSaveService gameSaveService;
    [SerializeField] private InventoryService inventoryService;
    [SerializeField] private GameSessionManager gameSessionManager;
    [SerializeField] private PlayerSpawnResolver playerSpawnResolver;
    [SerializeField] private GameManager gameManager;
    [SerializeField] private InputActionAsset inputActionsAsset;

    [Header("Runtime Managers (Optional References)")]
    [SerializeField] private AudioManager audioManager;
    [SerializeField] private RandomManager randomManager;
    [SerializeField] private FxPoolManager fxPoolManager;
    [SerializeField] private FxCameraShakeManager fxCameraShakeManager;
    [SerializeField] private FxHitStopManager fxHitStopManager;

    [Header("Behavior")]
    [SerializeField] private bool persistentAcrossScenes = true;
    [SerializeField] private bool applyUiStateOnSceneLoaded = true;
    [SerializeField] private bool enforceSingleEventSystem = true;
    [SerializeField] private bool preferInputSystemEventSystem = true;
    [SerializeField] private bool autoAddInputSystemUiModule = true;
    [SerializeField] private bool disableStandaloneInputModule = true;
    [SerializeField] private bool destroyDuplicateEventSystems = true;

    [Header("EventSystem Auto Create")]
    [SerializeField] private bool autoCreateEventSystemWhenMissing = true;
    [SerializeField] private GameObject eventSystemPrefab;
    [SerializeField] private string runtimeEventSystemName = "EventSystem";

    public SceneFlowManager SceneFlow => sceneFlowManager;
    public GlobalUIManager Ui => globalUiManager;
    public GameObject CameraRigRoot => cameraRigRoot;
    public Camera MainCamera => mainCamera;
    public GameSettingsService Settings => settingsService;
    public GameSaveService Save => gameSaveService;
    public InventoryService Inventory => inventoryService;
    public GameSessionManager Session => gameSessionManager;
    public PlayerSpawnResolver SpawnResolver => playerSpawnResolver;
    public GameManager Game => gameManager;
    public AudioManager Audio => audioManager;
    public RandomManager Random => randomManager;
    public FxPoolManager FxPool => fxPoolManager;
    public FxCameraShakeManager FxCameraShake => fxCameraShakeManager;
    public FxHitStopManager FxHitStop => fxHitStopManager;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        if (persistentAcrossScenes)
            DontDestroyOnLoad(gameObject);

        ResolveReferences();
        EnsureCoreManagers();
    }

    private void OnEnable()
    {
        if (Instance != this)
            return;

        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void Start()
    {
        if (Instance != this)
            return;

        ApplySceneManagedCameraAnchor(SceneManager.GetActiveScene());

        if (enforceSingleEventSystem)
            EnsureSingleEventSystem(SceneManager.GetActiveScene());

        if (applyUiStateOnSceneLoaded)
            ApplySceneUiState(SceneManager.GetActiveScene().name);
    }

    private void OnDisable()
    {
        if (Instance == this)
            SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnDestroy()
    {
        if (Instance != this)
            return;

        SceneManager.sceneLoaded -= OnSceneLoaded;
        Instance = null;
    }

    public static SceneFlowManager ResolveSceneFlowManager()
    {
        if (Instance != null && Instance.sceneFlowManager != null)
            return Instance.sceneFlowManager;

        return FindObjectOfType<SceneFlowManager>(true);
    }

    public static GameSessionManager ResolveGameSessionManager()
    {
        if (Instance != null && Instance.gameSessionManager != null)
            return Instance.gameSessionManager;

        return FindObjectOfType<GameSessionManager>(true);
    }

    public static GameSaveService ResolveGameSaveService()
    {
        if (Instance != null && Instance.gameSaveService != null)
            return Instance.gameSaveService;

        return FindObjectOfType<GameSaveService>(true);
    }

    public static InventoryService ResolveInventoryService()
    {
        if (Instance != null && Instance.inventoryService != null)
            return Instance.inventoryService;

        return FindObjectOfType<InventoryService>(true);
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ResolveReferences();

        ApplySceneManagedCameraAnchor(scene);

        if (settingsService != null && inputActionsAsset != null)
            settingsService.ApplyInputBindingOverrides(inputActionsAsset);

        if (enforceSingleEventSystem)
            EnsureSingleEventSystem(scene);

        SceneLoaded?.Invoke(scene, mode);

        if (!applyUiStateOnSceneLoaded)
            return;

        ApplySceneUiState(scene.name);
    }

    private void ApplySceneManagedCameraAnchor(Scene scene)
    {
        if (!scene.IsValid())
            return;

        SceneAlignmentAnchor anchor = SceneAlignmentAnchor.FindForScene(scene);
        if (anchor == null || !anchor.ApplyToManagedCameraOnSceneLoaded)
            return;

        Transform anchorTransform = anchor.CameraAnchor;
        if (anchorTransform == null)
            return;

        if (cameraRigRoot != null)
        {
            Transform rigTransform = cameraRigRoot.transform;
            rigTransform.position = anchorTransform.position;
            if (anchor.ApplyRotationToManagedCamera)
                rigTransform.rotation = anchorTransform.rotation;
            return;
        }

        if (mainCamera == null)
            return;

        Transform cameraTransform = mainCamera.transform;
        cameraTransform.position = anchorTransform.position;
        if (anchor.ApplyRotationToManagedCamera)
            cameraTransform.rotation = anchorTransform.rotation;
    }

    private void ApplySceneUiState(string sceneName)
    {
        if (globalUiManager == null)
            return;

        globalUiManager.ApplySceneContext(sceneName);
    }

    private void ResolveReferences()
    {
        sceneFlowManager = Resolve(sceneFlowManager);
        globalUiManager = Resolve(globalUiManager);
        settingsService = Resolve(settingsService);
        gameSaveService = Resolve(gameSaveService);
        inventoryService = Resolve(inventoryService);
        gameSessionManager = Resolve(gameSessionManager);
        playerSpawnResolver = Resolve(playerSpawnResolver);
        gameManager = Resolve(gameManager);

        audioManager = Resolve(audioManager);
        randomManager = Resolve(randomManager);
        fxPoolManager = Resolve(fxPoolManager);
        fxCameraShakeManager = Resolve(fxCameraShakeManager);
        fxHitStopManager = Resolve(fxHitStopManager);

        ResolveManagedCameraReferences();
    }

    private void ResolveManagedCameraReferences()
    {
        if (cameraRigRoot != null && mainCamera == null)
            mainCamera = cameraRigRoot.GetComponentInChildren<Camera>(true);

        if (mainCamera == null)
            mainCamera = GetComponentInChildren<Camera>(true);

        if (mainCamera != null && cameraRigRoot == null)
        {
            Transform rigRoot = mainCamera.transform;
            while (rigRoot.parent != null && rigRoot.parent != transform)
                rigRoot = rigRoot.parent;

            cameraRigRoot = rigRoot.gameObject;
        }
    }

    private void EnsureCoreManagers()
    {
        _ = GameSettingsService.Instance;
        if (settingsService == null)
            settingsService = GameSettingsService.Instance;

        _ = GameSaveService.Instance;
        if (gameSaveService == null)
            gameSaveService = GameSaveService.Instance;
        gameSaveService?.EnsureInitialized();

        _ = InventoryService.Instance;
        if (inventoryService == null)
            inventoryService = InventoryService.Instance;
        inventoryService?.EnsureInitialized();

        _ = GameSessionManager.Instance;
        if (gameSessionManager == null)
            gameSessionManager = GameSessionManager.Instance;

        if (settingsService != null && inputActionsAsset != null)
            settingsService.ApplyInputBindingOverrides(inputActionsAsset);
    }

    private void EnsureSingleEventSystem(Scene loadedScene)
    {
        EventSystem[] allEventSystems = FindObjectsOfType<EventSystem>(true);
        if (allEventSystems == null || allEventSystems.Length == 0)
        {
            EventSystem created = TryCreateEventSystem(loadedScene);
            if (created == null)
                return;

            allEventSystems = FindObjectsOfType<EventSystem>(true);
            if (allEventSystems == null || allEventSystems.Length == 0)
                allEventSystems = new[] { created };
        }

        EventSystem preferred = ResolvePreferredEventSystem(allEventSystems, loadedScene);
        if (preferred == null)
            preferred = allEventSystems[0];

        EnsurePreferredEventSystemInputModules(preferred);
        PromoteAsCurrentEventSystem(preferred);

        if (!destroyDuplicateEventSystems || allEventSystems.Length <= 1)
            return;

        for (int i = 0; i < allEventSystems.Length; i++)
        {
            EventSystem candidate = allEventSystems[i];
            if (candidate == null || candidate == preferred)
                continue;

            Destroy(candidate.gameObject);
        }
    }

    private EventSystem TryCreateEventSystem(Scene loadedScene)
    {
        if (!autoCreateEventSystemWhenMissing)
            return null;

        if (eventSystemPrefab != null)
        {
            GameObject prefabInstance = Instantiate(eventSystemPrefab);
            if (loadedScene.IsValid() && loadedScene.isLoaded && prefabInstance.scene != loadedScene)
                SceneManager.MoveGameObjectToScene(prefabInstance, loadedScene);

            EventSystem prefabEventSystem = prefabInstance.GetComponent<EventSystem>();
            if (prefabEventSystem == null)
                prefabEventSystem = prefabInstance.GetComponentInChildren<EventSystem>(true);

            if (prefabEventSystem == null)
            {
                Debug.LogError("[AppManager] EventSystem prefab has no EventSystem component.", prefabInstance);
                Destroy(prefabInstance);
                return null;
            }

            EnsurePreferredEventSystemInputModules(prefabEventSystem);
            return prefabEventSystem;
        }

        string eventSystemName = string.IsNullOrWhiteSpace(runtimeEventSystemName)
            ? "EventSystem"
            : runtimeEventSystemName.Trim();

        GameObject go = new GameObject(eventSystemName);
        if (loadedScene.IsValid() && loadedScene.isLoaded && go.scene != loadedScene)
            SceneManager.MoveGameObjectToScene(go, loadedScene);

        EventSystem createdEventSystem = go.AddComponent<EventSystem>();
        if (autoAddInputSystemUiModule)
        {
            InputSystemUIInputModule inputSystemModule = go.AddComponent<InputSystemUIInputModule>();
            if (inputActionsAsset != null)
                inputSystemModule.actionsAsset = inputActionsAsset;
        }

        return createdEventSystem;
    }

    private EventSystem ResolvePreferredEventSystem(EventSystem[] allEventSystems, Scene loadedScene)
    {
        EventSystem preferred = null;

        if (preferInputSystemEventSystem)
        {
            preferred = FindEventSystem(allEventSystems, loadedSceneOnly: true, activeOnly: true, requireInputSystemModule: true, loadedScene: loadedScene);
            if (preferred != null)
                return preferred;

            preferred = FindEventSystem(allEventSystems, loadedSceneOnly: false, activeOnly: true, requireInputSystemModule: true, loadedScene: loadedScene);
            if (preferred != null)
                return preferred;
        }

        preferred = FindEventSystem(allEventSystems, loadedSceneOnly: true, activeOnly: true, requireInputSystemModule: false, loadedScene: loadedScene);
        if (preferred != null)
            return preferred;

        preferred = FindEventSystem(allEventSystems, loadedSceneOnly: false, activeOnly: true, requireInputSystemModule: false, loadedScene: loadedScene);
        if (preferred != null)
            return preferred;

        if (preferInputSystemEventSystem)
        {
            preferred = FindEventSystem(allEventSystems, loadedSceneOnly: true, activeOnly: false, requireInputSystemModule: true, loadedScene: loadedScene);
            if (preferred != null)
                return preferred;

            preferred = FindEventSystem(allEventSystems, loadedSceneOnly: false, activeOnly: false, requireInputSystemModule: true, loadedScene: loadedScene);
            if (preferred != null)
                return preferred;
        }

        preferred = FindEventSystem(allEventSystems, loadedSceneOnly: true, activeOnly: false, requireInputSystemModule: false, loadedScene: loadedScene);
        if (preferred != null)
            return preferred;

        if (EventSystem.current != null)
            return EventSystem.current;

        return allEventSystems[0];
    }

    private static EventSystem FindEventSystem(
        EventSystem[] allEventSystems,
        bool loadedSceneOnly,
        bool activeOnly,
        bool requireInputSystemModule,
        Scene loadedScene)
    {
        for (int i = 0; i < allEventSystems.Length; i++)
        {
            EventSystem candidate = allEventSystems[i];
            if (candidate == null)
                continue;

            if (loadedSceneOnly && candidate.gameObject.scene != loadedScene)
                continue;

            if (activeOnly && !candidate.gameObject.activeInHierarchy)
                continue;

            if (requireInputSystemModule && candidate.GetComponent<InputSystemUIInputModule>() == null)
                continue;

            return candidate;
        }

        return null;
    }

    private void EnsurePreferredEventSystemInputModules(EventSystem preferred)
    {
        if (preferred == null)
            return;

        InputSystemUIInputModule inputSystemModule = preferred.GetComponent<InputSystemUIInputModule>();
        if (inputSystemModule == null && autoAddInputSystemUiModule)
        {
            inputSystemModule = preferred.gameObject.AddComponent<InputSystemUIInputModule>();
            if (inputActionsAsset != null)
                inputSystemModule.actionsAsset = inputActionsAsset;
        }

        if (!disableStandaloneInputModule || inputSystemModule == null)
            return;

        StandaloneInputModule standaloneModule = preferred.GetComponent<StandaloneInputModule>();
        if (standaloneModule != null && standaloneModule.enabled)
            standaloneModule.enabled = false;
    }

    private static void PromoteAsCurrentEventSystem(EventSystem preferred)
    {
        if (preferred == null)
            return;

        if (!preferred.gameObject.activeSelf)
            preferred.gameObject.SetActive(true);
        if (!preferred.enabled)
            preferred.enabled = true;

        if (EventSystem.current != preferred)
            EventSystem.current = preferred;
    }

    private static T Resolve<T>(T current) where T : MonoBehaviour
    {
        if (current != null)
            return current;

        return FindObjectOfType<T>(true);
    }
}
