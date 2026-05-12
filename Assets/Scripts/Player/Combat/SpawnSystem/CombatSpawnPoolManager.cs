using System.Collections.Generic;
using UnityEngine;

public sealed class CombatSpawnPoolManager : MonoBehaviour
{
    public static CombatSpawnPoolManager Instance => _instance;

    [SerializeField] private CombatSpawnPoolEntry[] pools;
    [SerializeField] private Transform defaultContainer;
    [SerializeField] private bool setAsGlobalOnAwake = true;
    [SerializeField] private bool keepAcrossScenes;
    [SerializeField] private bool destroyDuplicateInstances = true;
    [SerializeField] private bool logPoolExpansion;

    private static CombatSpawnPoolManager _instance;
    private readonly Dictionary<GameObject, Queue<CombatPooledSpawn>> _pool = new();
    private readonly Dictionary<GameObject, Transform> _containers = new();

    private void Awake()
    {
        EnsureGlobalInstance();
        if (setAsGlobalOnAwake && _instance != this)
            return;

        EnsureDefaultContainer();
        if (pools == null)
            return;

        for (int i = 0; i < pools.Length; i++)
            EnsurePool(pools[i].prefab, pools[i].prewarmCount, pools[i].container);
    }

    public void Prewarm(GameObject prefab, int count)
    {
        EnsurePool(prefab, count, null);
    }

    public T Spawn<T>(
        GameObject prefab,
        Vector3 position,
        Quaternion rotation,
        Transform parent = null,
        int minPoolSize = 0)
        where T : Component
    {
        GameObject instance = Spawn(prefab, position, rotation, parent, minPoolSize);
        return instance != null ? instance.GetComponent<T>() : null;
    }

    public GameObject Spawn(
        GameObject prefab,
        Vector3 position,
        Quaternion rotation,
        Transform parent = null,
        int minPoolSize = 0)
    {
        if (prefab == null)
            return null;

        EnsurePool(prefab, minPoolSize, null);
        Queue<CombatPooledSpawn> queue = _pool[prefab];
        CombatPooledSpawn pooled;
        if (queue.Count > 0)
        {
            pooled = queue.Dequeue();
        }
        else
        {
            pooled = CreateInstance(prefab, ResolveContainer(prefab));
            if (logPoolExpansion)
                Debug.Log($"[CombatSpawnPool] Pool expanded for prefab {prefab.name}", prefab);
        }

        Transform resolvedParent = parent != null ? parent : ResolveContainer(prefab);
        Transform pooledTransform = pooled.transform;
        pooledTransform.SetParent(resolvedParent, false);
        pooledTransform.SetPositionAndRotation(position, rotation);
        pooled.gameObject.SetActive(true);
        return pooled.gameObject;
    }

    public static void PrewarmGlobal(GameObject prefab, int count)
    {
        if (_instance == null || prefab == null || count <= 0)
            return;

        _instance.Prewarm(prefab, count);
    }

    public static T SpawnGlobal<T>(
        GameObject prefab,
        Vector3 position,
        Quaternion rotation,
        Transform parent = null,
        int minPoolSize = 0)
        where T : Component
    {
        if (prefab == null)
            return null;

        if (_instance != null)
            return _instance.Spawn<T>(prefab, position, rotation, parent, minPoolSize);

        GameObject instance = Instantiate(prefab, position, rotation, parent);
        CombatPooledSpawn pooled = instance.GetComponent<CombatPooledSpawn>();
        if (pooled == null)
            pooled = instance.AddComponent<CombatPooledSpawn>();
        pooled.Bind(null, prefab);
        return instance.GetComponent<T>();
    }

    internal void Release(CombatPooledSpawn instance)
    {
        if (instance == null)
            return;

        GameObject prefab = instance.Prefab;
        if (prefab == null)
        {
            instance.gameObject.SetActive(false);
            return;
        }

        EnsurePool(prefab, 0, null);
        instance.gameObject.SetActive(false);
        instance.transform.SetParent(ResolveContainer(prefab), false);
        _pool[prefab].Enqueue(instance);
    }

    private void EnsureGlobalInstance()
    {
        if (!setAsGlobalOnAwake)
            return;

        if (_instance != null && _instance != this)
        {
            Debug.LogWarning($"[CombatSpawnPool] Duplicate manager found on {name}, keeping {_instance.name}.", this);
            if (destroyDuplicateInstances)
                Destroy(gameObject);
            return;
        }

        _instance = this;
        if (keepAcrossScenes)
            DontDestroyOnLoad(gameObject);
    }

    private void EnsureDefaultContainer()
    {
        if (defaultContainer != null)
            return;

        GameObject go = new GameObject("CombatSpawnPoolContainer");
        go.transform.SetParent(transform, false);
        defaultContainer = go.transform;
    }

    private void EnsurePool(GameObject prefab, int minimumCount, Transform containerOverride)
    {
        if (prefab == null)
            return;

        if (!_pool.ContainsKey(prefab))
            _pool[prefab] = new Queue<CombatPooledSpawn>();

        if (!_containers.ContainsKey(prefab) || (_containers[prefab] == null && containerOverride != null))
            _containers[prefab] = containerOverride != null ? containerOverride : defaultContainer;

        Queue<CombatPooledSpawn> queue = _pool[prefab];
        while (queue.Count < minimumCount)
            queue.Enqueue(CreateInstance(prefab, ResolveContainer(prefab)));
    }

    private CombatPooledSpawn CreateInstance(GameObject prefab, Transform parent)
    {
        Transform container = parent != null ? parent : defaultContainer;
        GameObject go = Instantiate(prefab, container);
        CombatPooledSpawn pooled = go.GetComponent<CombatPooledSpawn>();
        if (pooled == null)
            pooled = go.AddComponent<CombatPooledSpawn>();
        pooled.Bind(this, prefab);
        go.SetActive(false);
        return pooled;
    }

    private Transform ResolveContainer(GameObject prefab)
    {
        if (prefab != null && _containers.TryGetValue(prefab, out Transform container) && container != null)
            return container;
        return defaultContainer;
    }
}

[System.Serializable]
public struct CombatSpawnPoolEntry
{
    public GameObject prefab;
    [Min(0)] public int prewarmCount;
    public Transform container;
}

public sealed class CombatPooledSpawn : MonoBehaviour
{
    public CombatSpawnPoolManager Manager { get; private set; }
    public GameObject Prefab { get; private set; }

    public void ReleaseSelf()
    {
        if (Manager != null)
            Manager.Release(this);
        else
            Destroy(gameObject);
    }

    internal void Bind(CombatSpawnPoolManager manager, GameObject prefab)
    {
        Manager = manager;
        Prefab = prefab;
    }
}
