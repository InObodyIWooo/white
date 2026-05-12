using System.Collections.Generic;
using UnityEngine;

public sealed class FxPoolManager : MonoBehaviour
{
    public static FxPoolManager Instance => _instance;

    [SerializeField] private FxPoolEntry[] pools;
    [SerializeField] private Transform defaultContainer;
    [SerializeField] private bool setAsGlobalOnAwake = true;
    [SerializeField] private bool keepAcrossScenes;
    [SerializeField] private bool destroyDuplicateInstances = true;
    [SerializeField] private bool logPoolExpansion;

    private static FxPoolManager _instance;
    private readonly Dictionary<GameObject, Queue<FxPooledInstance>> _pool = new();
    private readonly Dictionary<GameObject, Transform> _containers = new();
    private readonly Dictionary<GameObject, int> _activeCounts = new();

    private void Awake()
    {
        EnsureGlobalInstance();
        if (setAsGlobalOnAwake && _instance != this)
            return;

        EnsureDefaultContainer();

        if (pools == null) return;
        for (int i = 0; i < pools.Length; i++)
            CreatePool(pools[i]);
    }

    private void EnsureGlobalInstance()
    {
        if (!setAsGlobalOnAwake)
            return;

        if (_instance != null && _instance != this)
        {
            Debug.LogWarning($"[FX] Duplicate FxPoolManager found on {name}, keeping {_instance.name}.", this);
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

        var go = new GameObject("FxPoolContainer");
        go.transform.SetParent(transform, false);
        defaultContainer = go.transform;
    }

    public GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent = null)
    {
        FxHandle handle = Play(FxSpawnRequest.At(prefab, position, rotation, parent));
        return handle.GameObject;
    }

    public FxHandle Play(FxSpawnRequest request)
    {
        if (request.Prefab == null)
            return default;

        EnsurePool(request.Prefab);

        Queue<FxPooledInstance> queue = _pool[request.Prefab];
        FxPooledInstance pooled;
        if (queue.Count > 0)
        {
            pooled = queue.Dequeue();
        }
        else
        {
            pooled = CreateInstance(request.Prefab, ResolveContainer(request.Prefab));
            if (logPoolExpansion)
                Debug.Log($"[FX] Pool expanded for prefab {request.Prefab.name}", request.Prefab);
        }

        pooled.Configure(request, ResolveContainer(request.Prefab));
        pooled.gameObject.SetActive(true);
        TrackActiveCount(request.Prefab, 1);
        return new FxHandle(pooled);
    }

    public FxHandle PlayAt(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent = null)
    {
        return Play(FxSpawnRequest.At(prefab, position, rotation, parent));
    }

    public FxHandle PlayFollow(GameObject prefab, Transform followTarget, Vector3 localOffset, Quaternion localRotation, Transform parent = null)
    {
        return Play(FxSpawnRequest.Follow(prefab, followTarget, localOffset, localRotation, parent));
    }

    public static FxHandle PlayGlobal(FxSpawnRequest request)
    {
        return _instance != null ? _instance.Play(request) : default;
    }

    public static FxHandle PlayAtGlobal(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent = null)
    {
        return _instance != null ? _instance.PlayAt(prefab, position, rotation, parent) : default;
    }

    public static FxHandle PlayFollowGlobal(GameObject prefab, Transform followTarget, Vector3 localOffset, Quaternion localRotation, Transform parent = null)
    {
        return _instance != null ? _instance.PlayFollow(prefab, followTarget, localOffset, localRotation, parent) : default;
    }

    public void Release(GameObject prefab, GameObject instance)
    {
        if (prefab == null || instance == null) return;

        var pooled = instance.GetComponent<FxPooledInstance>();
        if (pooled == null)
        {
            instance.SetActive(false);
            Destroy(instance);
            return;
        }

        Release(pooled);
    }

    internal void Release(FxPooledInstance instance)
    {
        if (instance == null) return;
        GameObject prefab = instance.Prefab;
        if (prefab == null)
        {
            instance.gameObject.SetActive(false);
            return;
        }

        EnsurePool(prefab);
        instance.gameObject.SetActive(false);
        instance.transform.SetParent(ResolveContainer(prefab), false);
        _pool[prefab].Enqueue(instance);
        TrackActiveCount(prefab, -1);
    }

    private void EnsurePool(GameObject prefab)
    {
        if (prefab == null)
            return;

        if (_pool.ContainsKey(prefab))
            return;

        CreatePool(new FxPoolEntry { prefab = prefab, prewarmCount = 0, container = defaultContainer });
    }

    private void CreatePool(FxPoolEntry entry)
    {
        if (entry.prefab == null) return;

        if (!_pool.ContainsKey(entry.prefab))
            _pool[entry.prefab] = new Queue<FxPooledInstance>();

        _containers[entry.prefab] = entry.container != null ? entry.container : defaultContainer;

        for (int i = 0; i < entry.prewarmCount; i++)
        {
            FxPooledInstance instance = CreateInstance(entry.prefab, ResolveContainer(entry.prefab));
            instance.gameObject.SetActive(false);
            _pool[entry.prefab].Enqueue(instance);
        }
    }

    private FxPooledInstance CreateInstance(GameObject prefab, Transform parent)
    {
        Transform container = parent != null ? parent : ResolveContainer(prefab);
        GameObject go = Instantiate(prefab, container);
        var pooled = go.GetComponent<FxPooledInstance>();
        if (pooled == null)
            pooled = go.AddComponent<FxPooledInstance>();
        pooled.Bind(this, prefab);
        go.SetActive(false);
        return pooled;
    }

    private Transform ResolveContainer(GameObject prefab)
    {
        if (prefab == null) return defaultContainer;
        if (_containers.TryGetValue(prefab, out var container) && container != null)
            return container;
        return defaultContainer;
    }

    private void TrackActiveCount(GameObject prefab, int delta)
    {
        if (prefab == null)
            return;

        if (!_activeCounts.TryGetValue(prefab, out int count))
            count = 0;
        count = Mathf.Max(0, count + delta);
        _activeCounts[prefab] = count;
    }
}

[System.Serializable]
public struct FxPoolEntry
{
    public GameObject prefab;
    [Min(0)] public int prewarmCount;
    public Transform container;
}
