using System;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class InGameHudController : MonoBehaviour
{
    [Header("Runtime References")]
    [SerializeField] private HitEffectController hitEffectController;
    [SerializeField] private PlayerSkillManager skillManager;
    [SerializeField] private GuardMeterBank guardMeterBank;
    [SerializeField] private Transform guardFollowTarget;

    [Header("Canvas")]
    [SerializeField] private Canvas hudCanvas;
    [SerializeField] private Camera worldCamera;

    [Header("Auto Bind")]
    [SerializeField] private bool autoBindGuardSources = true;
    [SerializeField] private bool autoBindGuardFollowTarget = true;

    [Header("Health UI")]
    [SerializeField] private Slider healthBar;
    [SerializeField] private Slider trailingHealthBar;
    [SerializeField] private TMP_Text healthText;
    [SerializeField] private string healthFormat = "{0:0}/{1:0}";
    [SerializeField, Min(0f)] private float trailingHealthDelay = 0.12f;
    [SerializeField, Min(0f)] private float trailingHealthDrainSpeed = 90f;
    [SerializeField] private bool trailingHealthSnapOnHeal = true;

    [Header("Guard UI")]
    [SerializeField] private GameObject guardRoot;
    [SerializeField] private RectTransform guardRect;
    [SerializeField] private Slider guardBar;
    [SerializeField] private TMP_Text guardText;
    [SerializeField] private string guardFormat = "{0:0}/{1:0}";
    [SerializeField] private Vector3 guardWorldOffset = new Vector3(0f, 1.6f, 0f);
    [SerializeField] private bool hideGuardWithoutGuardSkill = true;
    [SerializeField] private bool showGuardOnlyOnConsume = true;
    [SerializeField, Min(0f)] private float guardVisibleDurationAfterConsume = 1.2f;
    [SerializeField, Min(0f)] private float guardConsumeDetectThreshold = 0.01f;
    [SerializeField, Min(0f)] private float guardDecreaseSmoothSpeed = 90f;
    [SerializeField] private bool guardSnapOnRecover = true;

    private CombatSkillSO _activeGuardSkill;
    private GuardFeatureSO _activeGuardFeature;
    private string _activeGuardMeterKey = "default";
    private bool _guardVisibleByData = true;
    private bool _guardVisibleByActivity;
    private float _guardVisibleTimer;
    private bool _hasGuardValueSample;
    private float _lastGuardValue;
    private bool _hasGuardDisplaySample;
    private float _guardDisplayCurrent;
    private float _guardDisplayTarget;
    private float _guardDisplayMax = 100f;
    private bool _guardUseConsumeVisibilityMode;
    private HitEffectController _boundHealthSource;
    private PlayerSkillManager _boundSkillManager;
    private GuardMeterBank _boundGuardMeterBank;
    private bool _usingSceneManagerFallback;
    private float _healthTrailingTarget;
    private float _healthTrailingDelayTimer;

    private void Awake()
    {
        if (hudCanvas == null)
            hudCanvas = GetComponentInParent<Canvas>();
        if (guardRoot == null && guardRect != null)
            guardRoot = guardRect.gameObject;
        if (worldCamera == null && hudCanvas != null && hudCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            worldCamera = hudCanvas.worldCamera;

    }

    private void OnEnable()
    {
        SubscribeSceneLoadedEvent();
        PlayerController.Spawned += OnPlayerSpawned;
        PlayerController.Despawned += OnPlayerDespawned;
        InitializeGuardVisibilityMode();
        RebindRuntimeReferences(forceHealthRebind: true);
    }

    private void OnValidate()
    {
        if (!Application.isPlaying || !isActiveAndEnabled)
            return;

        if (_guardUseConsumeVisibilityMode == showGuardOnlyOnConsume)
            return;

        InitializeGuardVisibilityMode();
        RefreshGuardUI();
        UpdateGuardPosition();
    }

    private void OnDisable()
    {
        PlayerController.Spawned -= OnPlayerSpawned;
        PlayerController.Despawned -= OnPlayerDespawned;
        UnsubscribeSceneLoadedEvent();

        if (_boundHealthSource != null)
            _boundHealthSource.HealthChanged -= OnHealthChanged;
        _boundHealthSource = null;
        if (_boundSkillManager != null)
            _boundSkillManager.SkillsChanged -= OnSkillsChanged;
        _boundSkillManager = null;
        if (_boundGuardMeterBank != null)
            _boundGuardMeterBank.MeterChanged -= OnGuardMeterChanged;
        _boundGuardMeterBank = null;
    }

    private void InitializeGuardVisibilityMode()
    {
        _guardUseConsumeVisibilityMode = showGuardOnlyOnConsume;
        ResetGuardActivityVisibility();
    }

    private void Update()
    {
        TickTrailingHealthBar();
        TickGuardVisibilityTimer();
        TickGuardDisplaySmoothing();
    }

    private void LateUpdate()
    {
        UpdateGuardPosition();
    }

    private void OnHealthChanged(float current, float max)
    {
        SetHealthUI(current, max, snapTrailing: false);
    }

    private void OnSkillsChanged()
    {
        RefreshGuardSkill();
        RefreshGuardUI();
    }

    private void RefreshHealthUI()
    {
        if (_boundHealthSource == null)
        {
            SetHealthUI(0f, 1f, snapTrailing: true);
            return;
        }

        SetHealthUI(_boundHealthSource.CurrentHealth, _boundHealthSource.MaxHealth, snapTrailing: true);
    }

    private void SetHealthUI(float current, float max, bool snapTrailing)
    {
        float safeMax = Mathf.Max(1f, max);
        float clampedCurrent = Mathf.Clamp(current, 0f, safeMax);

        if (healthBar != null)
        {
            healthBar.minValue = 0f;
            healthBar.maxValue = safeMax;
            healthBar.value = clampedCurrent;
        }

        _healthTrailingTarget = clampedCurrent;

        if (trailingHealthBar != null)
        {
            trailingHealthBar.minValue = 0f;
            trailingHealthBar.maxValue = safeMax;

            if (snapTrailing)
            {
                trailingHealthBar.value = clampedCurrent;
                _healthTrailingDelayTimer = 0f;
            }
            else if (clampedCurrent >= trailingHealthBar.value)
            {
                if (trailingHealthSnapOnHeal)
                    trailingHealthBar.value = clampedCurrent;
                _healthTrailingDelayTimer = 0f;
            }
            else
            {
                _healthTrailingDelayTimer = trailingHealthDelay;
            }
        }

        if (healthText != null)
            healthText.text = string.Format(healthFormat, clampedCurrent, safeMax);
    }

    private void TickTrailingHealthBar()
    {
        if (trailingHealthBar == null)
            return;

        float safeMax = Mathf.Max(1f, trailingHealthBar.maxValue);
        float target = Mathf.Clamp(_healthTrailingTarget, 0f, safeMax);
        float current = trailingHealthBar.value;

        if (Mathf.Abs(current - target) <= 0.001f)
        {
            trailingHealthBar.value = target;
            return;
        }

        if (current < target)
        {
            trailingHealthBar.value = target;
            _healthTrailingDelayTimer = 0f;
            return;
        }

        if (_healthTrailingDelayTimer > 0f)
        {
            _healthTrailingDelayTimer -= Time.unscaledDeltaTime;
            return;
        }

        if (trailingHealthDrainSpeed <= 0f)
        {
            trailingHealthBar.value = target;
            return;
        }

        trailingHealthBar.value = Mathf.MoveTowards(
            current,
            target,
            trailingHealthDrainSpeed * Time.unscaledDeltaTime);
    }

    private void RebindRuntimeReferences(bool forceHealthRebind)
    {
        BindHealthSource(forceHealthRebind);

        if (autoBindGuardSources || skillManager == null)
            BindSkillManager(ResolveSkillManager());
        else
            BindSkillManager(skillManager);

        if (autoBindGuardSources || guardMeterBank == null)
            BindGuardMeterBank(ResolveGuardMeterBank());
        else
            BindGuardMeterBank(guardMeterBank);

        if (autoBindGuardFollowTarget || guardFollowTarget == null)
            guardFollowTarget = ResolveGuardFollowTarget();

        ResetGuardDisplaySample();

        RefreshGuardSkill();
        RefreshGuardUI();
        UpdateGuardPosition();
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

    private void OnSceneLoaded(Scene _, LoadSceneMode __)
    {
        RebindRuntimeReferences(forceHealthRebind: true);
    }

    private void OnPlayerSpawned(PlayerController _)
    {
        RebindRuntimeReferences(forceHealthRebind: true);
    }

    private void OnPlayerDespawned(PlayerController _)
    {
        RebindRuntimeReferences(forceHealthRebind: true);
    }

    private void BindHealthSource(bool forceRebind)
    {
        HitEffectController resolved = ResolveHealthSource();
        if (!forceRebind && resolved == _boundHealthSource)
            return;

        if (_boundHealthSource != null)
            _boundHealthSource.HealthChanged -= OnHealthChanged;

        _boundHealthSource = resolved;
        hitEffectController = resolved;

        if (_boundHealthSource != null)
            _boundHealthSource.HealthChanged += OnHealthChanged;

        RefreshHealthUI();
    }

    private void BindSkillManager(PlayerSkillManager resolved)
    {
        if (resolved == _boundSkillManager)
            return;

        if (_boundSkillManager != null)
            _boundSkillManager.SkillsChanged -= OnSkillsChanged;

        _boundSkillManager = resolved;
        skillManager = resolved;

        if (_boundSkillManager != null)
            _boundSkillManager.SkillsChanged += OnSkillsChanged;
    }

    private void BindGuardMeterBank(GuardMeterBank resolved)
    {
        if (resolved == _boundGuardMeterBank)
        {
            guardMeterBank = resolved;
            return;
        }

        if (_boundGuardMeterBank != null)
            _boundGuardMeterBank.MeterChanged -= OnGuardMeterChanged;

        _boundGuardMeterBank = resolved;
        guardMeterBank = resolved;

        if (_boundGuardMeterBank != null)
            _boundGuardMeterBank.MeterChanged += OnGuardMeterChanged;
    }

    private void OnGuardMeterChanged(string meterKey, float current, float max)
    {
        if (_activeGuardSkill == null || guardMeterBank == null)
            return;

        if (!string.Equals(NormalizeMeterKey(meterKey), _activeGuardMeterKey, StringComparison.Ordinal))
            return;

        float safeMax = Mathf.Max(1f, max);
        float clampedCurrent = Mathf.Clamp(current, 0f, safeMax);
        TrackGuardActivity(clampedCurrent);
        SetGuardValueUI(clampedCurrent, safeMax);
    }

    private HitEffectController ResolveHealthSource()
    {
        PlayerController player = FindObjectOfType<PlayerController>(true);
        if (player != null)
        {
            HitEffectController playerHealth = player.HitEffects;
            if (playerHealth == null)
                playerHealth = player.GetComponentInChildren<HitEffectController>(true);
            if (playerHealth != null)
                return playerHealth;
        }

        return hitEffectController;
    }

    private PlayerSkillManager ResolveSkillManager()
    {
        PlayerController player = FindObjectOfType<PlayerController>(true);
        if (player != null)
        {
            PlayerSkillManager playerSkills = player.GetComponentInChildren<PlayerSkillManager>(true);
            if (playerSkills != null)
                return playerSkills;
        }

        if (skillManager != null)
            return skillManager;

        return FindObjectOfType<PlayerSkillManager>(true);
    }

    private GuardMeterBank ResolveGuardMeterBank()
    {
        if (_boundSkillManager != null)
        {
            GuardMeterBank skillBank = _boundSkillManager.GetComponentInChildren<GuardMeterBank>(true);
            if (skillBank != null)
                return skillBank;
        }

        PlayerController player = FindObjectOfType<PlayerController>(true);
        if (player != null)
        {
            GuardMeterBank playerBank = player.GetComponentInChildren<GuardMeterBank>(true);
            if (playerBank != null)
                return playerBank;
        }

        if (guardMeterBank != null)
            return guardMeterBank;

        return FindObjectOfType<GuardMeterBank>(true);
    }

    private Transform ResolveGuardFollowTarget()
    {
        if (guardMeterBank != null)
            return guardMeterBank.transform;
        if (_boundSkillManager != null)
            return _boundSkillManager.transform;
        if (_boundHealthSource != null)
            return _boundHealthSource.transform;

        PlayerController player = FindObjectOfType<PlayerController>(true);
        if (player != null)
            return player.transform;

        return guardFollowTarget;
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

    private void RefreshGuardSkill()
    {
        _activeGuardSkill = ResolveGuardSkill(out _activeGuardFeature);
        _activeGuardMeterKey = ResolveActiveGuardMeterKey();
        _guardVisibleByData = !hideGuardWithoutGuardSkill || _activeGuardSkill != null;

        if (!_guardVisibleByData)
            ResetGuardActivityVisibility();

        if (!_guardVisibleByData)
            SetGuardRootActive(false);
    }

    private CombatSkillSO ResolveGuardSkill(out GuardFeatureSO guardFeature)
    {
        guardFeature = null;
        if (skillManager == null)
            return null;

        CombatSkillSO skill1 = skillManager.EquippedSkill1;
        if (IsGuardSkill(skill1, out guardFeature))
            return skill1;

        CombatSkillSO skill2 = skillManager.EquippedSkill2;
        if (IsGuardSkill(skill2, out guardFeature))
            return skill2;

        return null;
    }

    private string ResolveActiveGuardMeterKey()
    {
        if (_activeGuardFeature != null && _activeGuardSkill != null)
            return NormalizeMeterKey(_activeGuardFeature.ResolveMeterKey(_activeGuardSkill));
        return "default";
    }

    private static string NormalizeMeterKey(string meterKey)
    {
        if (!string.IsNullOrWhiteSpace(meterKey))
            return meterKey.Trim();
        return "default";
    }

    private static bool IsGuardSkill(CombatSkillSO skill, out GuardFeatureSO guardFeature)
    {
        guardFeature = GuardFeatureSO.FindOnSkill(skill);
        if (skill == null || guardFeature == null || !guardFeature.HasGuardProfile)
            return false;

        CombatActionSO start = skill.action;
        if (start == null && skill.combo != null && skill.combo.actions != null && skill.combo.actions.Length > 0)
            start = skill.combo.actions[0];

        return start != null && start.actionType == CombatActionType.Block;
    }

    private void RefreshGuardUI()
    {
        if (guardBar == null && guardText == null)
            return;

        if (_activeGuardSkill == null || guardMeterBank == null)
        {
            ResetGuardActivityVisibility();
            ResetGuardDisplaySample();
            SetGuardValueUI(0f, 100f);
            return;
        }

        GuardMeterProfileSO profile = _activeGuardFeature != null ? _activeGuardFeature.GuardMeterProfile : null;
        float current;
        float max;
        guardMeterBank.TryGetCurrentAndMax(_activeGuardMeterKey, profile, out current, out max);
        max = Mathf.Max(1f, max);
        current = Mathf.Clamp(current, 0f, max);

        TrackGuardActivity(current);
        SetGuardValueUI(current, max);
    }

    private void SetGuardValueUI(float current, float max)
    {
        float safeMax = Mathf.Max(1f, max);
        float clampedCurrent = Mathf.Clamp(current, 0f, safeMax);
        _guardDisplayMax = safeMax;
        _guardDisplayTarget = clampedCurrent;

        if (!_hasGuardDisplaySample)
        {
            _hasGuardDisplaySample = true;
            _guardDisplayCurrent = clampedCurrent;
        }
        else if (guardSnapOnRecover && _guardDisplayTarget >= _guardDisplayCurrent)
        {
            _guardDisplayCurrent = _guardDisplayTarget;
        }

        ApplyGuardDisplayValue(_guardDisplayCurrent, _guardDisplayMax);
    }

    private void TrackGuardActivity(float current)
    {
        if (!_guardUseConsumeVisibilityMode)
            return;

        bool consumed = _hasGuardValueSample && current < (_lastGuardValue - guardConsumeDetectThreshold);
        _lastGuardValue = current;
        _hasGuardValueSample = true;

        if (!consumed)
            return;

        _guardVisibleByActivity = true;
        _guardVisibleTimer = guardVisibleDurationAfterConsume;
        SetGuardRootActive(true);
    }

    private void TickGuardDisplaySmoothing()
    {
        if (!_hasGuardDisplaySample)
            return;

        float safeMax = Mathf.Max(1f, _guardDisplayMax);
        _guardDisplayTarget = Mathf.Clamp(_guardDisplayTarget, 0f, safeMax);
        _guardDisplayCurrent = Mathf.Clamp(_guardDisplayCurrent, 0f, safeMax);

        if (_guardDisplayCurrent > _guardDisplayTarget)
        {
            if (guardDecreaseSmoothSpeed <= 0f)
                _guardDisplayCurrent = _guardDisplayTarget;
            else
            {
                _guardDisplayCurrent = Mathf.MoveTowards(
                    _guardDisplayCurrent,
                    _guardDisplayTarget,
                    guardDecreaseSmoothSpeed * Time.unscaledDeltaTime);
            }
        }
        else if (_guardDisplayCurrent < _guardDisplayTarget)
        {
            if (guardSnapOnRecover || guardDecreaseSmoothSpeed <= 0f)
                _guardDisplayCurrent = _guardDisplayTarget;
            else
            {
                _guardDisplayCurrent = Mathf.MoveTowards(
                    _guardDisplayCurrent,
                    _guardDisplayTarget,
                    guardDecreaseSmoothSpeed * Time.unscaledDeltaTime);
            }
        }

        ApplyGuardDisplayValue(_guardDisplayCurrent, safeMax);
    }

    private void ApplyGuardDisplayValue(float current, float max)
    {
        float safeMax = Mathf.Max(1f, max);
        float clampedCurrent = Mathf.Clamp(current, 0f, safeMax);

        if (guardBar != null)
        {
            guardBar.minValue = 0f;
            guardBar.maxValue = safeMax;
            guardBar.value = clampedCurrent;
        }

        if (guardText != null)
            guardText.text = string.Format(guardFormat, clampedCurrent, safeMax);
    }

    private void TickGuardVisibilityTimer()
    {
        if (!_guardUseConsumeVisibilityMode || !_guardVisibleByActivity || !_guardVisibleByData)
            return;

        if (_guardVisibleTimer <= 0f)
        {
            _guardVisibleByActivity = false;
            SetGuardRootActive(false);
            return;
        }

        _guardVisibleTimer = Mathf.Max(0f, _guardVisibleTimer - Time.unscaledDeltaTime);
        if (_guardVisibleTimer <= 0f)
        {
            _guardVisibleByActivity = false;
            SetGuardRootActive(false);
        }
    }

    private void ResetGuardActivityVisibility()
    {
        _guardVisibleByActivity = !_guardUseConsumeVisibilityMode;
        _guardVisibleTimer = 0f;
        _hasGuardValueSample = false;
        _lastGuardValue = 0f;
        if (_guardUseConsumeVisibilityMode)
            SetGuardRootActive(false);
    }

    private void ResetGuardDisplaySample()
    {
        _hasGuardDisplaySample = false;
        _guardDisplayCurrent = 0f;
        _guardDisplayTarget = 0f;
        _guardDisplayMax = 100f;
    }

    private void UpdateGuardPosition()
    {
        if (guardRect == null || hudCanvas == null)
            return;

        if (guardFollowTarget == null)
        {
            if (autoBindGuardFollowTarget)
                guardFollowTarget = ResolveGuardFollowTarget();
            if (guardFollowTarget == null)
            {
                SetGuardRootActive(false);
                return;
            }
        }

        if (!_guardVisibleByData || !_guardVisibleByActivity)
        {
            SetGuardRootActive(false);
            return;
        }

        Camera cam = ResolveWorldCamera();
        worldCamera = cam;
        if (cam == null)
        {
            SetGuardRootActive(false);
            return;
        }

        Vector3 worldPoint = guardFollowTarget.position + guardWorldOffset;
        Vector3 screenPoint = cam.WorldToScreenPoint(worldPoint);
        if (screenPoint.z <= 0f)
        {
            SetGuardRootActive(false);
            return;
        }

        SetGuardRootActive(true);

        RectTransform canvasRect = hudCanvas.transform as RectTransform;
        if (canvasRect == null)
            return;

        Camera uiCamera = hudCanvas.renderMode == RenderMode.ScreenSpaceOverlay
            ? null
            : (hudCanvas.worldCamera != null ? hudCanvas.worldCamera : cam);

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPoint, uiCamera, out Vector2 localPoint))
            guardRect.anchoredPosition = localPoint;
    }

    private void SetGuardRootActive(bool active)
    {
        if (guardRoot != null && guardRoot.activeSelf != active)
            guardRoot.SetActive(active);
    }
}
