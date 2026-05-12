using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class CheckpointSavePoint : MonoBehaviour
{
    [Header("Checkpoint")]
    [SerializeField] private string checkpointId = string.Empty;
    [SerializeField] private bool autoResolveCheckpointIdFromSpawnPoint = true;
    [SerializeField] private bool oneShot;

    [Header("Trigger")]
    [SerializeField] private bool useTrigger2D = true;

    private GameSessionManager _session;
    private bool _triggered;

    private void Awake()
    {
        _session = GameSessionManager.Instance;
        TryAutoResolveCheckpointId();
    }

    public void SaveNow()
    {
        PlayerController player = FindObjectOfType<PlayerController>();
        if (player == null)
            return;

        SaveWithPlayer(player);
    }

    public void SaveWithPlayer(PlayerController player)
    {
        if (player == null)
            return;
        if (oneShot && _triggered)
            return;

        if (_session == null)
            _session = GameSessionManager.Instance;
        if (_session == null)
            return;

        string id = ResolveCheckpointId();
        if (string.IsNullOrWhiteSpace(id))
        {
            Debug.LogWarning($"[Checkpoint] Missing checkpoint id on {name}.", this);
            return;
        }

        Vector3 playerPos = player.transform.position;
        _session.SaveCheckpoint(id, playerPos);
        _session.SetPendingSpawn(id, playerPos, hasFallbackPosition: true);
        _triggered = true;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!useTrigger2D)
            return;

        PlayerController player = other.GetComponentInParent<PlayerController>();
        if (player == null)
            return;

        SaveWithPlayer(player);
    }

    private string ResolveCheckpointId()
    {
        if (!string.IsNullOrWhiteSpace(checkpointId))
            return checkpointId.Trim();

        SceneSpawnPoint spawnPoint = GetComponent<SceneSpawnPoint>();
        if (spawnPoint != null && !string.IsNullOrWhiteSpace(spawnPoint.SpawnPointId))
            return spawnPoint.SpawnPointId.Trim();

        string sceneName = SceneManager.GetActiveScene().name;
        return $"{sceneName}_{name}";
    }

    private void TryAutoResolveCheckpointId()
    {
        if (!autoResolveCheckpointIdFromSpawnPoint || !string.IsNullOrWhiteSpace(checkpointId))
            return;

        SceneSpawnPoint spawnPoint = GetComponent<SceneSpawnPoint>();
        if (spawnPoint == null)
            return;

        if (!string.IsNullOrWhiteSpace(spawnPoint.SpawnPointId))
            checkpointId = spawnPoint.SpawnPointId.Trim();
    }
}
