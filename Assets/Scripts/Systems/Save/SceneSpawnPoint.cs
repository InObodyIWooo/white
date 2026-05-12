using UnityEngine;

public sealed class SceneSpawnPoint : MonoBehaviour
{
    [SerializeField] private string spawnPointId = "default";
    [SerializeField] private bool isDefaultPoint;

    public string SpawnPointId => spawnPointId;
    public bool IsDefaultPoint => isDefaultPoint;

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        Gizmos.color = isDefaultPoint ? Color.green : Color.cyan;
        Gizmos.DrawWireSphere(transform.position, 0.2f);
    }
#endif
}
