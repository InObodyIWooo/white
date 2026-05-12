using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class EnemyHealthBarManager : MonoBehaviour
{
    private sealed class BindingRecord
    {
        public EnemyHealthUiBinder binder;
        public EnemyHealthBarView view;
        public Action<float, float> healthChangedHandler;
        public Action diedHandler;
    }

    [Header("References")]
    [SerializeField] private Canvas hudCanvas;
    [SerializeField] private Camera worldCamera;
    [SerializeField] private RectTransform barsRoot;
    [SerializeField] private GameObject enemyHealthBarPrefab;

    [Header("Behavior")]
    [SerializeField] private bool scanSceneBindersOnEnable = true;
    [SerializeField] private bool createBarsRootWhenMissing = true;
    [SerializeField] private string barsRootName = "EnemyHealthBars";
    [SerializeField] private bool destroyDuplicateManagers = true;
    [SerializeField, Min(0)] private int prewarmCount = 8;
    [SerializeField, Min(0)] private int maxPoolSize = 24;
    [SerializeField] private bool hideWhenTargetOutsideViewport = true;
    [SerializeField, Min(0f)] private float viewportPadding = 0.02f;

    public static EnemyHealthBarManager Instance { get; private set; }

    private static readonly HashSet<EnemyHealthUiBinder> PendingBinders = new();

    private readonly List<BindingRecord> _records = new();
    private readonly Dictionary<EnemyHealthUiBinder, BindingRecord> _lookup = new();
    private readonly Queue<EnemyHealthBarView> _viewPool = new();

    public static void RequestRegister(EnemyHealthUiBinder binder)
    {
        if (binder == null)
            return;

        if (Instance != null && Instance.isActiveAndEnabled)
        {
            Instance.RegisterBinder(binder);
            return;
        }

        PendingBinders.Add(binder);
    }

    public static void RequestUnregister(EnemyHealthUiBinder binder)
    {
        if (binder == null)
            return;

        PendingBinders.Remove(binder);

        if (Instance != null && Instance.isActiveAndEnabled)
            Instance.UnregisterBinder(binder);
    }

    private void Awake()
    {
        ResolveReferences();
        EnsureBarsRoot();
    }

    private void OnEnable()
    {
        if (Instance != null && Instance != this)
        {
            if (destroyDuplicateManagers)
                Destroy(this);
            else
                enabled = false;
            return;
        }

        Instance = this;
        ResolveReferences();
        EnsureBarsRoot();
        PrewarmPool();
        RegisterPendingBinders();

        if (scanSceneBindersOnEnable)
            RegisterSceneBinders();
    }

    private void OnDisable()
    {
        if (Instance == this)
            Instance = null;

        ClearBindings();
        ClearPool();
    }

    private void Update()
    {
        float deltaTime = Time.deltaTime;
        for (int i = _records.Count - 1; i >= 0; i--)
        {
            BindingRecord record = _records[i];
            if (!IsRecordValid(record))
            {
                UnregisterRecord(record);
                continue;
            }

            record.view.Tick(deltaTime);
        }
    }

    private void LateUpdate()
    {
        if (_records.Count == 0)
            return;

        ResolveReferences();
        RectTransform canvasRect = hudCanvas != null ? hudCanvas.transform as RectTransform : null;
        Camera cam = ResolveWorldCamera();
        Camera uiCamera = hudCanvas == null || hudCanvas.renderMode == RenderMode.ScreenSpaceOverlay
            ? null
            : (hudCanvas.worldCamera != null ? hudCanvas.worldCamera : cam);

        for (int i = _records.Count - 1; i >= 0; i--)
        {
            BindingRecord record = _records[i];
            if (!IsRecordValid(record))
            {
                UnregisterRecord(record);
                continue;
            }

            if (record.binder.ReleaseViewWhenHealthDepleted &&
                record.binder.HealthSource.CurrentHealth <= 0f)
            {
                UnregisterRecord(record);
                continue;
            }

            if (!record.view.ShouldRender || !record.binder.gameObject.activeInHierarchy || cam == null || canvasRect == null)
            {
                record.view.SetTrackedVisible(false);
                continue;
            }

            Vector3 worldPoint = record.binder.ResolveWorldPoint();
            Vector3 viewportPoint = cam.WorldToViewportPoint(worldPoint);
            if (viewportPoint.z <= 0f)
            {
                record.view.SetTrackedVisible(false);
                continue;
            }

            if (hideWhenTargetOutsideViewport)
            {
                float min = 0f - Mathf.Max(0f, viewportPadding);
                float max = 1f + Mathf.Max(0f, viewportPadding);
                bool outsideViewport =
                    viewportPoint.x < min || viewportPoint.x > max ||
                    viewportPoint.y < min || viewportPoint.y > max;

                if (outsideViewport)
                {
                    record.view.SetTrackedVisible(false);
                    continue;
                }
            }

            Vector3 screenPoint = cam.WorldToScreenPoint(worldPoint);

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPoint, uiCamera, out Vector2 localPoint))
            {
                record.view.SetTrackedVisible(false);
                continue;
            }

            record.view.SetAnchoredPosition(localPoint);
            record.view.SetTrackedVisible(true);
        }
    }

    public void RegisterBinder(EnemyHealthUiBinder binder)
    {
        if (binder == null)
            return;
        if (!binder.isActiveAndEnabled || !binder.IsValid)
            return;
        if (_lookup.ContainsKey(binder))
            return;

        ResolveReferences();
        EnsureBarsRoot();
        if (barsRoot == null)
        {
            PendingBinders.Add(binder);
            return;
        }

        EnemyHealthBarView view = AcquireViewInstance();
        if (view == null)
        {
            PendingBinders.Add(binder);
            return;
        }

        view.Initialize();
        view.SetHealth(binder.HealthSource.CurrentHealth, binder.HealthSource.MaxHealth, snap: true);
        view.SetTrackedVisible(false);

        BindingRecord record = new BindingRecord
        {
            binder = binder,
            view = view
        };

        record.healthChangedHandler = (current, max) => OnBinderHealthChanged(record, current, max);
        record.diedHandler = () => OnBinderDied(record);

        binder.HealthSource.HealthChanged += record.healthChangedHandler;
        binder.HealthSource.Died += record.diedHandler;

        _records.Add(record);
        _lookup[binder] = record;
        PendingBinders.Remove(binder);
    }

    public void UnregisterBinder(EnemyHealthUiBinder binder)
    {
        if (binder == null)
            return;

        if (_lookup.TryGetValue(binder, out BindingRecord record))
            UnregisterRecord(record);
    }

    private void ResolveReferences()
    {
        if (hudCanvas == null)
            hudCanvas = GetComponentInParent<Canvas>();

        if (worldCamera == null && hudCanvas != null && hudCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            worldCamera = hudCanvas.worldCamera;
    }

    private Camera ResolveWorldCamera()
    {
        if (worldCamera != null)
            return worldCamera;

        if (hudCanvas != null &&
            hudCanvas.renderMode != RenderMode.ScreenSpaceOverlay &&
            hudCanvas.worldCamera != null)
        {
            return hudCanvas.worldCamera;
        }

        AppManager appManager = AppManager.Instance;
        if (appManager != null && appManager.MainCamera != null)
            return appManager.MainCamera;

        Camera main = Camera.main;
        if (main != null)
            return main;

        return FindObjectOfType<Camera>(true);
    }

    private void EnsureBarsRoot()
    {
        if (!createBarsRootWhenMissing)
            return;
        if (hudCanvas == null)
            return;

        if (barsRoot == null)
        {
            string resolvedName = string.IsNullOrWhiteSpace(barsRootName) ? "EnemyHealthBars" : barsRootName.Trim();
            Transform existing = hudCanvas.transform.Find(resolvedName);
            if (existing != null)
                barsRoot = existing as RectTransform;
        }

        if (barsRoot == null)
        {
            GameObject root = new(string.IsNullOrWhiteSpace(barsRootName) ? "EnemyHealthBars" : barsRootName, typeof(RectTransform));
            barsRoot = root.GetComponent<RectTransform>();
        }

        if (barsRoot.parent != hudCanvas.transform)
            barsRoot.SetParent(hudCanvas.transform, false);

        barsRoot.anchorMin = Vector2.zero;
        barsRoot.anchorMax = Vector2.one;
        barsRoot.offsetMin = Vector2.zero;
        barsRoot.offsetMax = Vector2.zero;
        barsRoot.pivot = new Vector2(0.5f, 0.5f);
        barsRoot.SetAsLastSibling();
    }

    private void PrewarmPool()
    {
        if (prewarmCount <= 0)
            return;

        int targetCount = Mathf.Max(0, prewarmCount);
        while (_viewPool.Count < targetCount)
        {
            EnemyHealthBarView view = CreateFreshViewInstance();
            if (view == null)
                break;

            ReleaseViewInstance(view);
        }
    }

    private EnemyHealthBarView AcquireViewInstance()
    {
        while (_viewPool.Count > 0)
        {
            EnemyHealthBarView pooled = _viewPool.Dequeue();
            if (pooled == null)
                continue;

            RectTransform pooledRect = pooled.transform as RectTransform;
            if (pooledRect != null && pooledRect.parent != barsRoot)
                pooledRect.SetParent(barsRoot, false);

            return pooled;
        }

        return CreateFreshViewInstance();
    }

    private EnemyHealthBarView CreateFreshViewInstance()
    {
        if (enemyHealthBarPrefab == null)
        {
            Debug.LogError("[EnemyHealthBarManager] Enemy health bar prefab is not assigned.", this);
            return null;
        }

        GameObject instance = Instantiate(enemyHealthBarPrefab, barsRoot);
        EnemyHealthBarView view = instance.GetComponent<EnemyHealthBarView>();
        if (view == null)
        {
            Debug.LogError("[EnemyHealthBarManager] Enemy health bar prefab is missing EnemyHealthBarView.", enemyHealthBarPrefab);
            Destroy(instance);
            return null;
        }

        RectTransform rect = view.transform as RectTransform;
        if (rect != null)
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
        }

        return view;
    }

    private void ReleaseViewInstance(EnemyHealthBarView view)
    {
        if (view == null)
            return;

        view.HideImmediate();
        view.SetTrackedVisible(false);

        RectTransform rect = view.transform as RectTransform;
        if (rect != null && barsRoot != null && rect.parent != barsRoot)
            rect.SetParent(barsRoot, false);

        int safeMaxPoolSize = Mathf.Max(0, maxPoolSize);
        if (safeMaxPoolSize > 0 && _viewPool.Count >= safeMaxPoolSize)
        {
            Destroy(view.gameObject);
            return;
        }

        _viewPool.Enqueue(view);
    }

    private void RegisterPendingBinders()
    {
        if (PendingBinders.Count == 0)
            return;

        EnemyHealthUiBinder[] snapshot = new EnemyHealthUiBinder[PendingBinders.Count];
        PendingBinders.CopyTo(snapshot);
        for (int i = 0; i < snapshot.Length; i++)
            RegisterBinder(snapshot[i]);
    }

    private void RegisterSceneBinders()
    {
        EnemyHealthUiBinder[] binders = FindObjectsOfType<EnemyHealthUiBinder>(true);
        for (int i = 0; i < binders.Length; i++)
            RegisterBinder(binders[i]);
    }

    private void OnBinderHealthChanged(BindingRecord record, float current, float max)
    {
        if (!IsRecordValid(record))
            return;

        record.view.SetHealth(current, max, snap: false);
    }

    private void OnBinderDied(BindingRecord record)
    {
        if (record != null &&
            record.binder != null &&
            !record.binder.ReleaseViewWhenHealthDepleted)
        {
            return;
        }

        if (record?.view != null)
            record.view.HideImmediate();

        UnregisterRecord(record);
    }

    private void UnregisterRecord(BindingRecord record)
    {
        if (record == null)
            return;

        if (record.binder != null && record.binder.HealthSource != null)
        {
            if (record.healthChangedHandler != null)
                record.binder.HealthSource.HealthChanged -= record.healthChangedHandler;
            if (record.diedHandler != null)
                record.binder.HealthSource.Died -= record.diedHandler;
        }

        if (record.binder != null)
            _lookup.Remove(record.binder);

        _records.Remove(record);

        if (record.view != null)
            ReleaseViewInstance(record.view);
    }

    private void ClearBindings()
    {
        for (int i = _records.Count - 1; i >= 0; i--)
            UnregisterRecord(_records[i]);

        _records.Clear();
        _lookup.Clear();
    }

    private void ClearPool()
    {
        while (_viewPool.Count > 0)
        {
            EnemyHealthBarView view = _viewPool.Dequeue();
            if (view != null)
                Destroy(view.gameObject);
        }
    }

    private static bool IsRecordValid(BindingRecord record)
    {
        return record != null &&
               record.binder != null &&
               record.binder.IsValid &&
               record.view != null;
    }
}
