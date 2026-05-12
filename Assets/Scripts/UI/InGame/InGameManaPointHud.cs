using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class InGameManaPointHud : MonoBehaviour
{
    [Header("Runtime References")]
    [SerializeField] private CombatResourceBank resourceBank;
    [SerializeField] private PlayerStatController statController;

    [Header("UI")]
    [SerializeField] private GameObject rootObject;
    [SerializeField] private Transform pointContainer;
    [SerializeField] private InGameManaPointView pointPrefab;
    [SerializeField] private bool hideWhenUnavailable = true;
    [SerializeField] private bool hideWhenMaxPointIsZero = false;

    [Header("Animation")]
    [SerializeField, Min(0f)] private float progressChangeDelay = 0.08f;
    [SerializeField, Min(0f)] private float progressChangeSpeed = 6f;

    [Header("Auto Bind")]
    [SerializeField] private bool autoResolveSources = true;

    private readonly List<InGameManaPointView> _points = new();
    private CombatResourceBank _boundResourceBank;
    private PlayerStatController _boundStatController;
    private bool _usingSceneManagerFallback;
    private bool _hasDisplayProgressSample;
    private float _displayProgressCurrent;
    private float _displayProgressTarget;
    private float _displayProgressDelayTimer;
    private int _displayMaxPointCount;

    private void Awake()
    {
        if (pointContainer == null)
            pointContainer = transform;
    }

    private void OnEnable()
    {
        SubscribeSceneLoadedEvent();
        PlayerController.Spawned += OnPlayerSpawned;
        PlayerController.Despawned += OnPlayerDespawned;
        RebindSources();
    }

    private void Update()
    {
        TickDisplayProgress();
    }

    private void OnDisable()
    {
        PlayerController.Spawned -= OnPlayerSpawned;
        PlayerController.Despawned -= OnPlayerDespawned;
        UnsubscribeSceneLoadedEvent();
        BindResourceBank(null);
        BindStatController(null);
        ResetDisplayProgress();
    }

    private void OnSceneLoaded(Scene _, LoadSceneMode __)
    {
        RebindSources();
    }

    private void OnPlayerSpawned(PlayerController _)
    {
        RebindSources();
    }

    private void OnPlayerDespawned(PlayerController _)
    {
        RebindSources();
    }

    private void RebindSources()
    {
        CombatResourceBank resolvedResourceBank = autoResolveSources ? ResolveResourceBank() : resourceBank;
        PlayerStatController resolvedStatController = autoResolveSources ? ResolveStatController() : statController;

        BindResourceBank(resolvedResourceBank);
        BindStatController(resolvedStatController);
        RefreshManaPointUI(snapImmediately: true);
    }

    private void BindResourceBank(CombatResourceBank resolved)
    {
        if (_boundResourceBank == resolved)
        {
            resourceBank = resolved;
            return;
        }

        if (_boundResourceBank != null)
            _boundResourceBank.ResourceChanged -= OnResourceChanged;

        _boundResourceBank = resolved;
        resourceBank = resolved;

        if (_boundResourceBank != null)
            _boundResourceBank.ResourceChanged += OnResourceChanged;
    }

    private void BindStatController(PlayerStatController resolved)
    {
        if (_boundStatController == resolved)
        {
            statController = resolved;
            return;
        }

        if (_boundStatController != null)
            _boundStatController.StatsChanged -= OnStatsChanged;

        _boundStatController = resolved;
        statController = resolved;

        if (_boundStatController != null)
            _boundStatController.StatsChanged += OnStatsChanged;
    }

    private void OnResourceChanged(CombatResourceChangedEvent evt)
    {
        if (evt.ResourceId != ResourceId.ManaCharge && evt.ResourceId != ResourceId.ManaPoint)
            return;

        RefreshManaPointUI(snapImmediately: false);
    }

    private void OnStatsChanged()
    {
        RefreshManaPointUI(snapImmediately: false);
    }

    private void RefreshManaPointUI(bool snapImmediately)
    {
        int maxPointCount = ResolveMaxPointCount();
        EnsurePointCount(maxPointCount);
        _displayMaxPointCount = maxPointCount;

        bool hasBank = _boundResourceBank != null;
        bool shouldShow = (!hideWhenUnavailable || hasBank) &&
                          (!hideWhenMaxPointIsZero || maxPointCount > 0);
        SetRootActive(shouldShow);

        if (!shouldShow || maxPointCount <= 0)
        {
            ResetDisplayProgress();
            ApplyPointDisplay(0f, maxPointCount);
            return;
        }

        float targetProgress = ResolveTargetProgress(hasBank, maxPointCount);
        if (snapImmediately || !_hasDisplayProgressSample)
        {
            _hasDisplayProgressSample = true;
            _displayProgressCurrent = targetProgress;
            _displayProgressTarget = targetProgress;
            _displayProgressDelayTimer = 0f;
            ApplyPointDisplay(_displayProgressCurrent, maxPointCount);
            return;
        }

        float previousTarget = _displayProgressTarget;
        _displayProgressTarget = targetProgress;
        bool isDecrease = targetProgress < _displayProgressCurrent - 0.0001f;
        bool wasSettled = Mathf.Abs(_displayProgressCurrent - previousTarget) <= 0.0001f &&
                          _displayProgressDelayTimer <= 0f;

        if (isDecrease)
        {
            _displayProgressDelayTimer = 0f;
        }
        else if (wasSettled && !Mathf.Approximately(previousTarget, targetProgress))
        {
            _displayProgressDelayTimer = progressChangeDelay;
        }

        ApplyPointDisplay(_displayProgressCurrent, maxPointCount);
    }

    private void EnsurePointCount(int targetCount)
    {
        if (pointContainer == null || pointPrefab == null)
            return;

        while (_points.Count < targetCount)
        {
            InGameManaPointView instance = Instantiate(pointPrefab, pointContainer);
            instance.gameObject.name = $"{pointPrefab.name}_{_points.Count}";
            instance.gameObject.SetActive(true);
            _points.Add(instance);
        }

        for (int i = _points.Count - 1; i >= targetCount; i--)
        {
            if (_points[i] != null)
                Destroy(_points[i].gameObject);
            _points.RemoveAt(i);
        }
    }

    private int ResolveMaxPointCount()
    {
        if (_boundResourceBank != null)
            return Mathf.Max(0, Mathf.RoundToInt(_boundResourceBank.GetMax(ResourceId.ManaPoint)));

        if (_boundStatController != null)
            return Mathf.Max(0, _boundStatController.GetRoundedValue(ActorStatId.ManaPointMax));

        return 0;
    }

    private float ResolveChargeThreshold()
    {
        if (_boundResourceBank != null)
            return _boundResourceBank.ManaPointValue;

        if (_boundStatController != null)
            return _boundStatController.GetValue(ActorStatId.ManaChargeThreshold);

        return 100f;
    }

    private CombatResourceBank ResolveResourceBank()
    {
        PlayerController player = FindObjectOfType<PlayerController>(true);
        if (player != null && player.ResourceBank != null)
            return player.ResourceBank;

        if (resourceBank != null)
            return resourceBank;

        return FindObjectOfType<CombatResourceBank>(true);
    }

    private PlayerStatController ResolveStatController()
    {
        PlayerController player = FindObjectOfType<PlayerController>(true);
        if (player != null && player.StatController != null)
            return player.StatController;

        if (_boundResourceBank != null)
        {
            PlayerStatController bankStats = _boundResourceBank.GetComponentInParent<PlayerStatController>();
            if (bankStats != null)
                return bankStats;
        }

        if (resourceBank != null)
        {
            PlayerStatController bankStats = resourceBank.GetComponentInParent<PlayerStatController>();
            if (bankStats != null)
                return bankStats;
        }

        if (statController != null)
            return statController;

        return FindObjectOfType<PlayerStatController>(true);
    }

    private void SetRootActive(bool active)
    {
        if (rootObject == null || rootObject == gameObject)
            return;

        if (rootObject.activeSelf != active)
            rootObject.SetActive(active);
    }

    private void TickDisplayProgress()
    {
        if (!_hasDisplayProgressSample)
            return;

        if (_displayProgressDelayTimer > 0f)
        {
            _displayProgressDelayTimer = Mathf.Max(0f, _displayProgressDelayTimer - Time.unscaledDeltaTime);
            return;
        }

        float clampedTarget = Mathf.Clamp(_displayProgressTarget, 0f, Mathf.Max(0, _displayMaxPointCount));
        if (Mathf.Abs(_displayProgressCurrent - clampedTarget) <= 0.0001f)
        {
            _displayProgressCurrent = clampedTarget;
            ApplyPointDisplay(_displayProgressCurrent, _displayMaxPointCount);
            return;
        }

        if (progressChangeSpeed <= 0f)
            _displayProgressCurrent = clampedTarget;
        else
        {
            _displayProgressCurrent = Mathf.MoveTowards(
                _displayProgressCurrent,
                clampedTarget,
                progressChangeSpeed * Time.unscaledDeltaTime);
        }

        ApplyPointDisplay(_displayProgressCurrent, _displayMaxPointCount);
    }

    private float ResolveTargetProgress(bool hasBank, int maxPointCount)
    {
        if (!hasBank || maxPointCount <= 0)
            return 0f;

        float currentCharge = Mathf.Max(0f, _boundResourceBank.ManaCharge);
        float pointValue = Mathf.Max(1f, ResolveChargeThreshold());
        return Mathf.Clamp(currentCharge / pointValue, 0f, maxPointCount);
    }

    private void ApplyPointDisplay(float totalProgress, int maxPointCount)
    {
        float clampedProgress = Mathf.Clamp(totalProgress, 0f, Mathf.Max(0, maxPointCount));

        for (int i = 0; i < _points.Count; i++)
        {
            float fillAmount = Mathf.Clamp01(clampedProgress - i);
            bool filled = fillAmount >= 0.999f;
            _points[i].SetState(fillAmount, filled);
        }
    }

    private void ResetDisplayProgress()
    {
        _hasDisplayProgressSample = false;
        _displayProgressCurrent = 0f;
        _displayProgressTarget = 0f;
        _displayProgressDelayTimer = 0f;
        _displayMaxPointCount = 0;
    }

    private void SubscribeSceneLoadedEvent()
    {
        if (AppManager.Instance != null)
        {
            AppManager.SceneLoaded += OnSceneLoaded;
            _usingSceneManagerFallback = false;
            return;
        }

        SceneManager.sceneLoaded += OnSceneLoaded;
        _usingSceneManagerFallback = true;
    }

    private void UnsubscribeSceneLoadedEvent()
    {
        if (_usingSceneManagerFallback)
            SceneManager.sceneLoaded -= OnSceneLoaded;
        else
            AppManager.SceneLoaded -= OnSceneLoaded;

        _usingSceneManagerFallback = false;
    }
}
