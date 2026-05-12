using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class GameManager : MonoBehaviour
{
    [Header("Singleton")]
    [SerializeField] private bool persistentAcrossScenes = true;

    [Header("Scene Filter")]
    [SerializeField] private bool requireSceneSpawnPointForBootstrap = true;
    [SerializeField] private string[] excludedSceneNames = { "MainMenu" };

    [Header("Player Bootstrap")]
    [SerializeField] private bool autoInitializePlayer = true;
    [SerializeField] private GameObject playerPrefab;
    [SerializeField] private bool reuseScenePlayerIfPresent = true;
    [SerializeField] private string spawnedPlayerName = "Player";

    [Header("Camera Follow Binding")]
    [SerializeField] private bool autoBindVirtualCameraFollow = true;
    [SerializeField] private bool autoBindVirtualCameraLookAt = false;
    [SerializeField] private bool overwriteExistingVirtualCameraTargets = true;
    [SerializeField] private bool includeInactiveVirtualCameras = true;

    [Header("Debug")]
    [SerializeField] private bool logWarnings = true;

    public static GameManager Instance => _instance;
    public static bool HasInstance => _instance != null;

    private static GameManager _instance;
    private static Type _cachedVirtualCameraBaseType;
    private static bool _virtualCameraTypeResolved;
    private PlayerController _lastLoadedPersistentStatePlayer;

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        if (persistentAcrossScenes)
            DontDestroyOnLoad(gameObject);

        SceneManager.sceneLoaded += OnSceneLoaded;
        PlayerController.Spawned += OnPlayerSpawned;
    }

    private void Start()
    {
        BootstrapScene(SceneManager.GetActiveScene());
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        PlayerController.Spawned -= OnPlayerSpawned;

        if (_instance == this)
            _instance = null;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        BootstrapScene(scene);
    }

    private void OnPlayerSpawned(PlayerController player)
    {
        if (player == null)
            return;

        LoadPersistentStateIfNeeded(player);

        if (!autoBindVirtualCameraFollow)
            return;

        Scene activeScene = SceneManager.GetActiveScene();
        if (!activeScene.IsValid())
            return;
        if (player.gameObject.scene != activeScene)
            return;

        BindVirtualCameraTargets(activeScene, player.transform);
    }

    private void BootstrapScene(Scene scene)
    {
        if (!scene.IsValid())
            return;
        if (IsSceneExcluded(scene.name))
        {
            TryBindSceneAnchorVirtualCameraTarget(scene);
            return;
        }

        bool allowBootstrap = !requireSceneSpawnPointForBootstrap || SceneHasSpawnPoint(scene);
        if (!allowBootstrap)
        {
            TryBindSceneAnchorVirtualCameraTarget(scene);
            return;
        }

        PlayerController player = EnsurePlayer(scene);
        LoadPersistentStateIfNeeded(player);

        if (player != null && autoBindVirtualCameraFollow)
            BindVirtualCameraTargets(scene, player.transform);
        else
            TryBindSceneAnchorVirtualCameraTarget(scene);
    }

    private PlayerController EnsurePlayer(Scene scene)
    {
        PlayerController existing = FindScenePlayer(scene);
        if (existing != null && reuseScenePlayerIfPresent)
            return existing;

        if (!autoInitializePlayer)
            return existing;

        if (playerPrefab == null)
        {
            Warn($"[GameManager] Player prefab is missing. Scene: {scene.name}");
            return existing;
        }

        Vector3 spawnPosition = ResolveSpawnPosition(scene);
        GameObject spawnedObject = Instantiate(playerPrefab, spawnPosition, Quaternion.identity);
        if (!string.IsNullOrWhiteSpace(spawnedPlayerName))
            spawnedObject.name = spawnedPlayerName.Trim();

        PlayerController spawned = spawnedObject.GetComponent<PlayerController>();
        if (spawned == null)
            spawned = spawnedObject.GetComponentInChildren<PlayerController>(true);
        if (spawned == null)
        {
            Warn($"[GameManager] Spawned player prefab '{spawnedObject.name}' has no PlayerController in hierarchy.");
            return null;
        }

        return spawned;
    }

    private Vector3 ResolveSpawnPosition(Scene scene)
    {
        if (TryResolvePendingSpawnPosition(scene, out Vector3 pendingPosition))
            return pendingPosition;

        if (TryFindDefaultSpawnPoint(scene, out Vector3 defaultPosition))
            return defaultPosition;

        if (TryFindAnySpawnPoint(scene, out Vector3 anyPosition))
            return anyPosition;

        return Vector3.zero;
    }

    private static bool TryResolvePendingSpawnPosition(Scene scene, out Vector3 position)
    {
        position = Vector3.zero;

        if (!GameSessionManager.HasInstance)
            return false;

        GameSessionManager session = GameSessionManager.Instance;
        if (session == null)
            return false;

        if (!session.TryPeekPendingSpawn(out string spawnPointId, out Vector3 fallbackPosition, out bool hasFallbackPosition))
            return false;

        if (!string.IsNullOrWhiteSpace(spawnPointId) && TryFindSpawnPointById(scene, spawnPointId, out position))
            return true;

        if (hasFallbackPosition)
        {
            position = fallbackPosition;
            return true;
        }

        return false;
    }

    private static bool TryFindSpawnPointById(Scene scene, string spawnPointId, out Vector3 position)
    {
        position = Vector3.zero;
        if (string.IsNullOrWhiteSpace(spawnPointId))
            return false;

        SceneSpawnPoint[] points = FindObjectsOfType<SceneSpawnPoint>(true);
        for (int i = 0; i < points.Length; i++)
        {
            SceneSpawnPoint point = points[i];
            if (point == null || point.gameObject.scene != scene)
                continue;
            if (!string.Equals(point.SpawnPointId?.Trim(), spawnPointId.Trim(), StringComparison.OrdinalIgnoreCase))
                continue;

            position = point.transform.position;
            return true;
        }

        return false;
    }

    private static bool TryFindDefaultSpawnPoint(Scene scene, out Vector3 position)
    {
        position = Vector3.zero;

        SceneSpawnPoint[] points = FindObjectsOfType<SceneSpawnPoint>(true);
        for (int i = 0; i < points.Length; i++)
        {
            SceneSpawnPoint point = points[i];
            if (point == null || point.gameObject.scene != scene || !point.IsDefaultPoint)
                continue;

            position = point.transform.position;
            return true;
        }

        return false;
    }

    private static bool TryFindAnySpawnPoint(Scene scene, out Vector3 position)
    {
        position = Vector3.zero;

        SceneSpawnPoint[] points = FindObjectsOfType<SceneSpawnPoint>(true);
        for (int i = 0; i < points.Length; i++)
        {
            SceneSpawnPoint point = points[i];
            if (point == null || point.gameObject.scene != scene)
                continue;

            position = point.transform.position;
            return true;
        }

        return false;
    }

    private static bool SceneHasSpawnPoint(Scene scene)
    {
        SceneSpawnPoint[] points = FindObjectsOfType<SceneSpawnPoint>(true);
        for (int i = 0; i < points.Length; i++)
        {
            SceneSpawnPoint point = points[i];
            if (point != null && point.gameObject.scene == scene)
                return true;
        }

        return false;
    }

    private static PlayerController FindScenePlayer(Scene scene)
    {
        PlayerController[] players = FindObjectsOfType<PlayerController>(true);
        for (int i = 0; i < players.Length; i++)
        {
            PlayerController player = players[i];
            if (player != null && player.gameObject.scene == scene)
                return player;
        }

        return null;
    }

    private void BindVirtualCameraTargets(Scene scene, Transform target)
    {
        BindVirtualCameraTargets(scene, target, autoBindVirtualCameraFollow, autoBindVirtualCameraLookAt);
    }

    private void BindVirtualCameraTargets(Scene scene, Transform target, bool bindFollow, bool bindLookAt)
    {
        if (target == null)
            return;

        MonoBehaviour[] components = FindObjectsOfType<MonoBehaviour>(includeInactiveVirtualCameras);
        for (int i = 0; i < components.Length; i++)
        {
            MonoBehaviour component = components[i];
            if (component == null)
                continue;
            if (component.gameObject.scene != scene && !BelongsToManagedCameraRig(component.gameObject))
                continue;
            if (!IsVirtualCameraComponent(component))
                continue;

            if (bindFollow)
            {
                TrySetTransformMember(
                    component,
                    overwriteExistingVirtualCameraTargets,
                    target,
                    "Follow",
                    "m_Follow");
            }

            if (bindLookAt)
            {
                TrySetTransformMember(
                    component,
                    overwriteExistingVirtualCameraTargets,
                    target,
                    "LookAt",
                    "m_LookAt");
            }
        }
    }

    private void TryBindSceneAnchorVirtualCameraTarget(Scene scene)
    {
        if (!scene.IsValid())
            return;

        SceneAlignmentAnchor anchor = SceneAlignmentAnchor.FindForScene(scene);
        if (anchor == null)
            return;

        Transform target = anchor.CameraAnchor;
        if (target == null)
            return;

        bool bindFollow = autoBindVirtualCameraFollow && anchor.ApplyToVirtualCameraFollowOnSceneLoaded;
        bool bindLookAt = autoBindVirtualCameraLookAt && anchor.ApplyToVirtualCameraLookAtOnSceneLoaded;
        if (!bindFollow && !bindLookAt)
            return;

        BindVirtualCameraTargets(scene, target, bindFollow, bindLookAt);
    }

    private static bool BelongsToManagedCameraRig(GameObject candidate)
    {
        if (candidate == null || AppManager.Instance == null || AppManager.Instance.CameraRigRoot == null)
            return false;

        Transform runtimeRoot = AppManager.Instance.CameraRigRoot.transform;
        Transform current = candidate.transform;
        while (current != null)
        {
            if (current == runtimeRoot)
                return true;
            current = current.parent;
        }

        return false;
    }

    private void LoadPersistentStateIfNeeded(PlayerController player)
    {
        if (player == null || _lastLoadedPersistentStatePlayer == player)
            return;

        GameSaveService saveService = GameSaveService.HasInstance ? GameSaveService.Instance : null;
        player.LoadPersistentState(saveService);
        _lastLoadedPersistentStatePlayer = player;
    }

    private static bool IsVirtualCameraComponent(MonoBehaviour component)
    {
        if (component == null)
            return false;

        Type virtualCameraBaseType = ResolveVirtualCameraBaseType();
        if (virtualCameraBaseType != null)
            return virtualCameraBaseType.IsAssignableFrom(component.GetType());

        Type t = component.GetType();
        while (t != null)
        {
            string name = t.Name;
            if (name.IndexOf("CinemachineVirtualCamera", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            if (name.IndexOf("CinemachineCamera", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            if (name.IndexOf("CinemachineFreeLook", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            t = t.BaseType;
        }

        return false;
    }

    private static Type ResolveVirtualCameraBaseType()
    {
        if (_virtualCameraTypeResolved)
            return _cachedVirtualCameraBaseType;

        _virtualCameraTypeResolved = true;
        _cachedVirtualCameraBaseType =
            Type.GetType("Cinemachine.CinemachineVirtualCameraBase, Cinemachine") ??
            Type.GetType("Unity.Cinemachine.CinemachineVirtualCameraBase, Unity.Cinemachine");

        return _cachedVirtualCameraBaseType;
    }

    private static bool TrySetTransformMember(
        object target,
        bool overwriteExistingTarget,
        Transform value,
        params string[] memberNames)
    {
        if (target == null || value == null || memberNames == null || memberNames.Length == 0)
            return false;

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        Type type = target.GetType();

        for (int i = 0; i < memberNames.Length; i++)
        {
            string name = memberNames[i];
            if (string.IsNullOrWhiteSpace(name))
                continue;

            for (Type cursor = type; cursor != null; cursor = cursor.BaseType)
            {
                PropertyInfo prop = cursor.GetProperty(name, flags);
                if (prop != null && typeof(Transform).IsAssignableFrom(prop.PropertyType) && prop.CanRead && prop.CanWrite)
                {
                    Transform existing = prop.GetValue(target, null) as Transform;
                    if (!overwriteExistingTarget && existing != null && existing != value)
                        return false;
                    if (existing == value)
                        return false;

                    prop.SetValue(target, value, null);
                    return true;
                }

                FieldInfo field = cursor.GetField(name, flags);
                if (field != null && typeof(Transform).IsAssignableFrom(field.FieldType))
                {
                    Transform existing = field.GetValue(target) as Transform;
                    if (!overwriteExistingTarget && existing != null && existing != value)
                        return false;
                    if (existing == value)
                        return false;

                    field.SetValue(target, value);
                    return true;
                }
            }
        }

        return false;
    }

    private bool IsSceneExcluded(string sceneName)
    {
        if (string.IsNullOrWhiteSpace(sceneName) || excludedSceneNames == null)
            return false;

        string trimmed = sceneName.Trim();
        for (int i = 0; i < excludedSceneNames.Length; i++)
        {
            string excluded = excludedSceneNames[i];
            if (string.IsNullOrWhiteSpace(excluded))
                continue;

            if (string.Equals(trimmed, excluded.Trim(), StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private void Warn(string message)
    {
        if (!logWarnings)
            return;
        Debug.LogWarning(message, this);
    }
}
