using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class PlayerSpawnResolver : MonoBehaviour
{
    [Header("Behavior")]
    [SerializeField] private bool resolveOnStartupScene = true;
    [SerializeField, Min(1)] private int maxFramesToWaitForPlayer = 120;
    [SerializeField] private bool logWarnings = true;

    private GameSessionManager _gameSessionManager;

    private void Awake()
    {
        _gameSessionManager = GameSessionManager.Instance;
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void Start()
    {
        if (resolveOnStartupScene)
            StartCoroutine(CoResolveSpawn(SceneManager.GetActiveScene()));
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        StartCoroutine(CoResolveSpawn(scene));
    }

    private IEnumerator CoResolveSpawn(Scene scene)
    {
        // Wait one frame so the newly loaded scene can finish object initialization.
        yield return null;

        if (_gameSessionManager == null)
            _gameSessionManager = GameSessionManager.Instance;
        if (_gameSessionManager == null)
            yield break;

        if (!_gameSessionManager.TryPeekPendingSpawn(out _, out _, out _))
            yield break;

        PlayerController player = null;
        for (int i = 0; i < maxFramesToWaitForPlayer; i++)
        {
            player = FindObjectOfType<PlayerController>();
            if (player != null)
                break;

            yield return null;
        }

        if (player == null)
        {
            yield break;
        }

        if (!_gameSessionManager.TryConsumePendingSpawn(out string spawnPointId, out Vector3 fallbackPosition, out bool hasFallbackPosition))
            yield break;

        if (TryFindSpawnPointPosition(scene, spawnPointId, out Vector3 spawnPosition))
        {
            player.Revive(spawnPosition);
            yield break;
        }

        if (hasFallbackPosition)
        {
            player.Revive(fallbackPosition);
            yield break;
        }

        if (TryFindDefaultSpawnPointPosition(scene, out spawnPosition))
        {
            player.Revive(spawnPosition);
            yield break;
        }

        if (logWarnings)
            Debug.LogWarning($"[Spawn] Could not resolve spawn point '{spawnPointId}' in scene '{scene.name}'.");
    }

    private static bool TryFindSpawnPointPosition(Scene scene, string spawnPointId, out Vector3 spawnPosition)
    {
        spawnPosition = Vector3.zero;
        if (string.IsNullOrWhiteSpace(spawnPointId))
            return false;

        SceneSpawnPoint[] points = FindObjectsOfType<SceneSpawnPoint>(true);
        for (int i = 0; i < points.Length; i++)
        {
            SceneSpawnPoint point = points[i];
            if (point == null || point.gameObject.scene != scene)
                continue;
            if (!string.Equals(point.SpawnPointId?.Trim(), spawnPointId.Trim(), System.StringComparison.OrdinalIgnoreCase))
                continue;

            spawnPosition = point.transform.position;
            return true;
        }

        return false;
    }

    private static bool TryFindDefaultSpawnPointPosition(Scene scene, out Vector3 spawnPosition)
    {
        spawnPosition = Vector3.zero;
        SceneSpawnPoint[] points = FindObjectsOfType<SceneSpawnPoint>(true);
        for (int i = 0; i < points.Length; i++)
        {
            SceneSpawnPoint point = points[i];
            if (point == null || point.gameObject.scene != scene)
                continue;
            if (!point.IsDefaultPoint)
                continue;

            spawnPosition = point.transform.position;
            return true;
        }

        return false;
    }
}
