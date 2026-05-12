using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class ElementalStatusController : MonoBehaviour
{
    [Serializable]
    private struct BurnInstance
    {
        public int sourceKey;
        public float tickDamage;
        public float tickInterval;
        public float remainingDuration;
        public float tickTimer;
        public bool canCritical;
        public float criticalChance;
        public float criticalMultiplier;
    }

    [Header("References")]
    [SerializeField] private DamageReceiver receiver;
    [SerializeField] private HitEffectController healthSource;
    [SerializeField] private MonoBehaviour elementalStatusTargetBehaviour;

    [Header("Config")]
    [SerializeField] private ElementalStatusConfigSO config;

    [Header("Runtime")]
    [SerializeField] private int runtimeBurnCount;
    [SerializeField] private float runtimeShockBuildUp;
    [SerializeField] private float runtimeFrostBuildUp;
    [SerializeField] private bool runtimeFrozen;

    public event Action<ElementType, bool> StatusActiveChanged;
    public event Action<ElementType, int> StatusCountChanged;
    public event Action<ElementType> ElementalEffectTriggered;

    public bool HasBurn => _burns.Count > 0;
    public int BurnStackCount => _burns.Count;
    public bool HasShockBuildUp => _shockBuildUp > 0f;
    public bool HasFrostBuildUp => _frostBuildUp > 0f;
    public float ShockBuildUpNormalized => ShockThreshold > 0f ? Mathf.Clamp01(_shockBuildUp / ShockThreshold) : 0f;
    public float FrostBuildUpNormalized => FrostThreshold > 0f ? Mathf.Clamp01(_frostBuildUp / FrostThreshold) : 0f;
    public bool IsFrozen => _isFrozen;

    private float ShockThreshold => config != null ? config.ShockThreshold : ElementalStatusConfigSO.DefaultShockThreshold;
    private float ShockResetDelay => config != null ? config.ShockResetDelay : ElementalStatusConfigSO.DefaultShockResetDelay;
    private float FrostThreshold => config != null ? config.FrostThreshold : ElementalStatusConfigSO.DefaultFrostThreshold;
    private float FrostResetDelay => config != null ? config.FrostResetDelay : ElementalStatusConfigSO.DefaultFrostResetDelay;
    private float FreezeDuration => config != null ? config.FreezeDuration : ElementalStatusConfigSO.DefaultFreezeDuration;
    private float MaxSlowPercent => config != null ? config.MaxSlowPercent : ElementalStatusConfigSO.DefaultMaxSlowPercent;

    private readonly Dictionary<int, BurnInstance> _burns = new();
    private float _shockBuildUp;
    private float _shockTimeSinceLastApply;
    private float _shockTriggerDamage;
    private bool _shockCanCritical;
    private float _shockCriticalChance;
    private float _shockCriticalMultiplier = 1f;
    private float _frostBuildUp;
    private float _frostTimeSinceLastApply;
    private float _freezeTimer;
    private bool _isFrozen;
    private float _activeFreezeDurationMultiplier = 1f;
    private float _activeFrostSlowMultiplier = 1f;
    private bool _lastBurnActive;
    private bool _lastShockActive;
    private bool _lastFrostActive;
    private int _lastBurnCount;
    private int _lastShockCount;
    private int _lastFrostCount;
    private IElementalStatusTarget _elementalStatusTarget;

    private void Awake()
    {
        ResolveReferences();
    }

    private void OnEnable()
    {
        ResolveReferences();
        if (receiver != null)
            receiver.HitResolved += OnHitResolved;
        if (healthSource != null)
            healthSource.Died += OnDied;
    }

    private void OnDisable()
    {
        if (receiver != null)
            receiver.HitResolved -= OnHitResolved;
        if (healthSource != null)
            healthSource.Died -= OnDied;

        ClearAllStates(resetMovement: true);
    }

    private void Update()
    {
        if (healthSource == null || healthSource.IsDead)
            return;

        float deltaTime = Mathf.Max(0f, Time.deltaTime);
        TickBurns(deltaTime);
        TickShock(deltaTime);
        TickFrost(deltaTime);
        SyncRuntimeDebug();
        SyncStatusFeedbackState();
    }

    private void OnHitResolved(HitResult result)
    {
        if (healthSource == null || healthSource.IsDead)
            return;

        ResolvedElementalEffect[] effects = result.ElementalEffects;
        if (effects == null || effects.Length == 0)
            return;

        for (int i = 0; i < effects.Length; i++)
        {
            ResolvedElementalEffect effect = effects[i];
            switch (effect.Definition.elementType)
            {
                case ElementType.Fire:
                    ApplyBurn(effect);
                    break;

                case ElementType.Thunder:
                    ApplyShock(effect);
                    break;

                case ElementType.Ice:
                    ApplyFrost(effect);
                    break;
            }
        }

        SyncRuntimeDebug();
        SyncStatusFeedbackState();
    }

    private void OnDied()
    {
        ClearAllStates(resetMovement: true);
    }

    private void ResolveReferences()
    {
        if (receiver == null)
            receiver = GetComponentInParent<DamageReceiver>();
        if (healthSource == null)
            healthSource = GetComponentInParent<HitEffectController>();
        ResolveElementalStatusTarget();
    }

    private void ApplyBurn(ResolvedElementalEffect effect)
    {
        ElementalEffectDefinition definition = effect.Definition;
        if (definition.burnDamagePerTick <= 0f || definition.burnDuration <= 0f)
            return;

        BurnInstance instance;
        if (_burns.TryGetValue(effect.SourceKey, out BurnInstance existing))
        {
            instance = existing;
            instance.tickDamage = Mathf.Max(existing.tickDamage, definition.burnDamagePerTick);
            instance.tickInterval = definition.ResolveBurnTickInterval();
            instance.remainingDuration = Mathf.Max(0f, definition.burnDuration);
            instance.tickTimer = Mathf.Min(existing.tickTimer, instance.tickInterval);
            instance.canCritical = effect.CanCritical;
            instance.criticalChance = effect.CriticalChance;
            instance.criticalMultiplier = effect.CriticalMultiplier;
        }
        else
        {
            instance = new BurnInstance
            {
                sourceKey = effect.SourceKey,
                tickDamage = Mathf.Max(0f, definition.burnDamagePerTick),
                tickInterval = definition.ResolveBurnTickInterval(),
                remainingDuration = Mathf.Max(0f, definition.burnDuration),
                tickTimer = 0f,
                canCritical = effect.CanCritical,
                criticalChance = effect.CriticalChance,
                criticalMultiplier = effect.CriticalMultiplier
            };
        }

        _burns[effect.SourceKey] = instance;
    }

    private void ApplyShock(ResolvedElementalEffect effect)
    {
        ElementalEffectDefinition definition = effect.Definition;
        if (definition.shockBuildUp <= 0f && definition.shockTriggerDamage <= 0f)
            return;

        _shockBuildUp += Mathf.Max(0f, definition.shockBuildUp);
        _shockTriggerDamage = Mathf.Max(_shockTriggerDamage, definition.shockTriggerDamage);
        _shockTimeSinceLastApply = 0f;
        _shockCanCritical |= effect.CanCritical;
        _shockCriticalChance = Mathf.Max(_shockCriticalChance, effect.CriticalChance);
        _shockCriticalMultiplier = Mathf.Max(_shockCriticalMultiplier, effect.CriticalMultiplier);

        if (_shockBuildUp >= ShockThreshold)
        {
            float burstDamage = Mathf.Max(0f, _shockTriggerDamage);
            bool isCritical = _shockCanCritical &&
                              burstDamage > 0f &&
                              RandomManager.Chance(_shockCriticalChance, RandomStream.Combat);
            if (isCritical)
                burstDamage *= Mathf.Max(1f, _shockCriticalMultiplier);

            if (burstDamage > 0f)
            {
                healthSource?.ApplySecondaryDamage(burstDamage, DamageType.Thunder, isCritical);
                ElementalEffectTriggered?.Invoke(ElementType.Thunder);
            }

            ClearShockState();
        }
    }

    private void ApplyFrost(ResolvedElementalEffect effect)
    {
        ElementalEffectDefinition definition = effect.Definition;
        if (definition.frostBuildUp <= 0f)
            return;

        _frostTimeSinceLastApply = 0f;
        _activeFreezeDurationMultiplier = Mathf.Max(_activeFreezeDurationMultiplier, effect.FreezeDurationMultiplier);
        _activeFrostSlowMultiplier = Mathf.Max(_activeFrostSlowMultiplier, effect.FrostSlowMultiplier);

        if (_isFrozen)
        {
            _freezeTimer = Mathf.Max(_freezeTimer, ResolveFreezeDuration(effect.FreezeDurationMultiplier));
            return;
        }

        _frostBuildUp += Mathf.Max(0f, definition.frostBuildUp);
        UpdateSlowState();

        if (_frostBuildUp >= FrostThreshold)
            BeginFreeze(Mathf.Max(effect.FreezeDurationMultiplier, _activeFreezeDurationMultiplier));
    }

    private void TickBurns(float deltaTime)
    {
        if (_burns.Count == 0 || deltaTime <= 0f)
            return;

        var keys = new List<int>(_burns.Keys);
        List<int> expiredKeys = null;
        for (int i = 0; i < keys.Count; i++)
        {
            int key = keys[i];
            if (!_burns.TryGetValue(key, out BurnInstance instance))
                continue;

            instance.remainingDuration = Mathf.Max(0f, instance.remainingDuration - deltaTime);
            instance.tickTimer += deltaTime;

            while (instance.tickTimer >= instance.tickInterval && instance.remainingDuration > 0f)
            {
                instance.tickTimer -= instance.tickInterval;
                float tickDamage = instance.tickDamage;
                bool isCritical = instance.canCritical &&
                                  tickDamage > 0f &&
                                  RandomManager.Chance(instance.criticalChance, RandomStream.Combat);
                if (isCritical)
                    tickDamage *= Mathf.Max(1f, instance.criticalMultiplier);

                if (tickDamage > 0f)
                    healthSource?.ApplySecondaryDamage(tickDamage, DamageType.Fire, isCritical);

                if (healthSource != null && healthSource.IsDead)
                    break;
            }

            if (instance.remainingDuration <= 0f || (healthSource != null && healthSource.IsDead))
            {
                expiredKeys ??= new List<int>(4);
                expiredKeys.Add(key);
                continue;
            }

            _burns[key] = instance;
        }

        if (expiredKeys == null)
            return;

        for (int i = 0; i < expiredKeys.Count; i++)
            _burns.Remove(expiredKeys[i]);
    }

    private void TickShock(float deltaTime)
    {
        if (_shockBuildUp <= 0f || deltaTime <= 0f)
            return;

        _shockTimeSinceLastApply += deltaTime;
        if (_shockTimeSinceLastApply < ShockResetDelay)
            return;

        ClearShockState();
    }

    private void TickFrost(float deltaTime)
    {
        if (_isFrozen)
        {
            _freezeTimer = Mathf.Max(0f, _freezeTimer - deltaTime);
            if (_freezeTimer <= 0f)
                EndFreeze();
            return;
        }

        if (_frostBuildUp <= 0f || deltaTime <= 0f)
            return;

        _frostTimeSinceLastApply += deltaTime;
        if (_frostTimeSinceLastApply < FrostResetDelay)
            return;

        ClearFrostAccumulation();
    }

    private void BeginFreeze(float durationMultiplier)
    {
        _isFrozen = true;
        _activeFreezeDurationMultiplier = Mathf.Max(0.01f, durationMultiplier);
        _freezeTimer = ResolveFreezeDuration(durationMultiplier);
        _frostBuildUp = 0f;
        _elementalStatusTarget?.BeginElementalFreeze();
        _elementalStatusTarget?.SetElementalMoveSpeedMultiplier(0f);
    }

    private void EndFreeze()
    {
        _isFrozen = false;
        _freezeTimer = 0f;
        _activeFreezeDurationMultiplier = 1f;
        ClearFrostAccumulation();
        _elementalStatusTarget?.EndElementalFreeze();
    }

    private void ClearAllStates(bool resetMovement)
    {
        _burns.Clear();
        ClearShockState();
        _frostBuildUp = 0f;
        _frostTimeSinceLastApply = 0f;
        _freezeTimer = 0f;
        _isFrozen = false;
        _activeFreezeDurationMultiplier = 1f;
        _activeFrostSlowMultiplier = 1f;

        if (resetMovement && _elementalStatusTarget != null)
        {
            _elementalStatusTarget.EndElementalFreeze();
            _elementalStatusTarget.SetElementalMoveSpeedMultiplier(1f);
        }

        SyncRuntimeDebug();
        SyncStatusFeedbackState(force: true);
    }

    private void ClearShockState()
    {
        _shockBuildUp = 0f;
        _shockTriggerDamage = 0f;
        _shockTimeSinceLastApply = 0f;
        _shockCanCritical = false;
        _shockCriticalChance = 0f;
        _shockCriticalMultiplier = 1f;
    }

    private void ClearFrostAccumulation()
    {
        _frostBuildUp = 0f;
        _frostTimeSinceLastApply = 0f;
        _activeFrostSlowMultiplier = 1f;
        UpdateSlowState();
    }

    private void UpdateSlowState()
    {
        if (_elementalStatusTarget == null)
            return;

        if (_isFrozen)
        {
            _elementalStatusTarget.SetElementalMoveSpeedMultiplier(0f);
            return;
        }

        float normalized = FrostThreshold > 0f ? Mathf.Clamp01(_frostBuildUp / FrostThreshold) : 0f;
        float slowPercent = Mathf.Clamp01(normalized * MaxSlowPercent * Mathf.Max(0f, _activeFrostSlowMultiplier));
        _elementalStatusTarget.SetElementalMoveSpeedMultiplier(Mathf.Clamp01(1f - slowPercent));
    }

    private void ResolveElementalStatusTarget()
    {
        if (elementalStatusTargetBehaviour is IElementalStatusTarget assignedTarget)
        {
            _elementalStatusTarget = assignedTarget;
            return;
        }

        _elementalStatusTarget = GetComponentInParent<IElementalStatusTarget>();
        if (_elementalStatusTarget == null)
            _elementalStatusTarget = GetComponentInChildren<IElementalStatusTarget>(true);

        elementalStatusTargetBehaviour = _elementalStatusTarget as MonoBehaviour;
    }

    private float ResolveFreezeDuration(float durationMultiplier)
    {
        return FreezeDuration * Mathf.Max(0.01f, durationMultiplier);
    }

    private void SyncRuntimeDebug()
    {
        runtimeBurnCount = _burns.Count;
        runtimeShockBuildUp = _shockBuildUp;
        runtimeFrostBuildUp = _frostBuildUp;
        runtimeFrozen = _isFrozen;
    }

    public bool IsElementStatusActive(ElementType elementType)
    {
        return elementType switch
        {
            ElementType.Fire => HasBurn,
            ElementType.Thunder => HasShockBuildUp,
            ElementType.Ice => HasFrostBuildUp || IsFrozen,
            _ => false
        };
    }

    private void SyncStatusFeedbackState(bool force = false)
    {
        bool burnActive = IsElementStatusActive(ElementType.Fire);
        bool shockActive = IsElementStatusActive(ElementType.Thunder);
        bool frostActive = IsElementStatusActive(ElementType.Ice);
        int burnCount = BurnStackCount;
        int shockCount = shockActive ? 1 : 0;
        int frostCount = frostActive ? 1 : 0;

        if (force || burnActive != _lastBurnActive)
            StatusActiveChanged?.Invoke(ElementType.Fire, burnActive);
        if (force || shockActive != _lastShockActive)
            StatusActiveChanged?.Invoke(ElementType.Thunder, shockActive);
        if (force || frostActive != _lastFrostActive)
            StatusActiveChanged?.Invoke(ElementType.Ice, frostActive);
        if (force || burnCount != _lastBurnCount)
            StatusCountChanged?.Invoke(ElementType.Fire, burnCount);
        if (force || shockCount != _lastShockCount)
            StatusCountChanged?.Invoke(ElementType.Thunder, shockCount);
        if (force || frostCount != _lastFrostCount)
            StatusCountChanged?.Invoke(ElementType.Ice, frostCount);

        _lastBurnActive = burnActive;
        _lastShockActive = shockActive;
        _lastFrostActive = frostActive;
        _lastBurnCount = burnCount;
        _lastShockCount = shockCount;
        _lastFrostCount = frostCount;
    }
}
