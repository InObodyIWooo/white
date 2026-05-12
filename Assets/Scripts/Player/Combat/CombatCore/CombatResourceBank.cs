using System;
using UnityEngine;

public enum ResourceId
{
    Health = 0,
    ManaCharge = 1,
    ManaPoint = 2
}

public enum CombatResourceChangeReason
{
    Unknown = 0,
    Initialize = 1,
    ActionHit = 2,
    TookHit = 3,
    BlockSuccess = 4,
    ParrySuccess = 5,
    Transaction = 6,
    StatRefresh = 7
}

public readonly struct CombatResourceChangedEvent
{
    public readonly ResourceId ResourceId;
    public readonly float PreviousValue;
    public readonly float NewValue;
    public readonly CombatResourceChangeReason Reason;

    public CombatResourceChangedEvent(ResourceId resourceId, float previousValue, float newValue, CombatResourceChangeReason reason)
    {
        ResourceId = resourceId;
        PreviousValue = previousValue;
        NewValue = newValue;
        Reason = reason;
    }
}

[DisallowMultipleComponent]
public sealed class CombatResourceBank : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private CombatController combat;
    [SerializeField] private PlayerStatController statController;
    [SerializeField] private CombatEntryController entryController;
    [SerializeField] private HitEffectController healthController;

    [Header("Initial Resources")]
    [SerializeField, Min(0f)] private float initialManaCharge;
    [SerializeField, Min(0)] private int initialManaPoint;

    public event Action<CombatResourceChangedEvent> ResourceChanged;

    public float ManaCharge => _manaCharge;
    public int ManaPoint => GetDerivedManaPointCount(_manaCharge, GetManaPointMax(), GetManaPointValue());
    public float ManaPointValue => GetManaPointValue();
    public float CurrentHealth => healthController != null ? healthController.CurrentHealth : 0f;

    private CombatEventHub _boundEvents;
    private PlayerStatController _boundStatController;
    private float _manaCharge;
    private int _cachedManaPointMax;
    private float _cachedManaPointValue = 100f;
    private bool _initialized;

    private void Awake()
    {
        ResolveReferences();
    }

    private void OnDisable()
    {
        BindCombatEvents(null);
        BindStatController(null);
    }

    public void Initialize(
        PlayerController owner,
        PlayerStatController stats,
        CombatController combatController,
        HitEffectController hitEffects,
        CombatEntryController entries = null)
    {
        if (combatController != null)
            combat = combatController;
        if (stats != null)
            statController = stats;
        if (entries != null)
            entryController = entries;
        if (hitEffects != null)
            healthController = hitEffects;

        if (owner != null)
        {
            if (combat == null)
                combat = owner.GetComponentInChildren<CombatController>(true);
            if (statController == null)
                statController = owner.StatController;
            if (entryController == null)
                entryController = owner.Context != null ? owner.Context.CombatEntries : null;
            if (healthController == null)
                healthController = owner.HitEffects;
        }

        ResolveReferences();
        BindStatController(statController);
        BindCombatEvents(combat != null ? combat.Events : null);

        if (!_initialized)
        {
            float pointValue = GetManaPointValue();
            _manaCharge = Mathf.Max(0f, initialManaCharge) + (Mathf.Max(0, initialManaPoint) * pointValue);
            _initialized = true;
        }

        ReconcileToStatLimits(CombatResourceChangeReason.Initialize);
    }

    public float GetCurrent(ResourceId resourceId)
    {
        return resourceId switch
        {
            ResourceId.Health => healthController != null ? healthController.CurrentHealth : 0f,
            ResourceId.ManaCharge => _manaCharge,
            ResourceId.ManaPoint => ManaPoint,
            _ => 0f
        };
    }

    public float GetMax(ResourceId resourceId)
    {
        return resourceId switch
        {
            ResourceId.Health => healthController != null ? healthController.MaxHealth : 0f,
            ResourceId.ManaCharge => GetMaxManaCharge(),
            ResourceId.ManaPoint => GetManaPointMax(),
            _ => 0f
        };
    }

    public bool HasAmount(ResourceId resourceId, float amount)
    {
        float safeAmount = Mathf.Max(0f, amount);
        if (safeAmount <= 0f)
            return true;

        return resourceId switch
        {
            ResourceId.Health => healthController != null && healthController.CanSpendHealth(safeAmount),
            ResourceId.ManaCharge => _manaCharge >= safeAmount,
            ResourceId.ManaPoint => ManaPoint >= Mathf.CeilToInt(safeAmount),
            _ => false
        };
    }

    public bool TryConsume(ResourceId resourceId, float amount, CombatResourceChangeReason reason = CombatResourceChangeReason.Transaction)
    {
        float safeAmount = Mathf.Max(0f, amount);
        if (safeAmount <= 0f)
            return true;

        switch (resourceId)
        {
            case ResourceId.Health:
                return TrySpendHealth(safeAmount, reason);

            case ResourceId.ManaCharge:
                return TrySpendManaCharge(safeAmount, reason);

            case ResourceId.ManaPoint:
                return TrySpendManaPoint(Mathf.CeilToInt(safeAmount), reason);

            default:
                return false;
        }
    }

    public float Gain(ResourceId resourceId, float amount, CombatResourceChangeReason reason = CombatResourceChangeReason.Transaction)
    {
        float safeAmount = Mathf.Max(0f, amount);
        if (safeAmount <= 0f)
            return 0f;

        switch (resourceId)
        {
            case ResourceId.Health:
                return healthController != null ? healthController.RestoreHealth(safeAmount) : 0f;

            case ResourceId.ManaCharge:
                return GainManaCharge(safeAmount, reason, scaleWithEnergyGainRate: false);

            case ResourceId.ManaPoint:
                return GainManaPoint(Mathf.FloorToInt(safeAmount), reason);

            default:
                return 0f;
        }
    }

    public float GainManaCharge(float baseAmount, CombatResourceChangeReason reason, bool scaleWithEnergyGainRate = true)
    {
        float safeAmount = Mathf.Max(0f, baseAmount);
        if (safeAmount <= 0f)
            return 0f;

        float scaledAmount = scaleWithEnergyGainRate ? safeAmount * GetEnergyGainRate() : safeAmount;
        float previousCharge = _manaCharge;
        int previousPoint = ManaPoint;
        SetManaCharge(_manaCharge + scaledAmount, previousPoint, reason, raiseEvents: true);
        return _manaCharge - previousCharge;
    }

    public float GainManaPoint(int amount, CombatResourceChangeReason reason)
    {
        int safeAmount = Mathf.Max(0, amount);
        if (safeAmount <= 0)
            return 0f;

        int previousPoint = ManaPoint;
        SetManaCharge(_manaCharge + (safeAmount * GetManaPointValue()), previousPoint, reason, raiseEvents: true);
        return ManaPoint - previousPoint;
    }

    public void ReconcileToStatLimits(
        CombatResourceChangeReason reason = CombatResourceChangeReason.StatRefresh,
        bool raiseEvents = true)
    {
        int previousPoint = GetDerivedManaPointCount(_manaCharge, _cachedManaPointMax, _cachedManaPointValue);
        float previousCharge = _manaCharge;
        int maxPoint = GetManaPointMax();
        float pointValue = GetManaPointValue();

        _manaCharge = ClampManaCharge(_manaCharge, maxPoint, pointValue);
        _cachedManaPointMax = maxPoint;
        _cachedManaPointValue = pointValue;

        if (raiseEvents && !Mathf.Approximately(previousCharge, _manaCharge))
            RaiseChanged(ResourceId.ManaCharge, previousCharge, _manaCharge, reason);

        int newPoint = GetDerivedManaPointCount(_manaCharge, maxPoint, pointValue);
        if (raiseEvents && previousPoint != newPoint)
            RaiseChanged(ResourceId.ManaPoint, previousPoint, newPoint, reason);
    }

    private void ResolveReferences()
    {
        if (combat == null)
            combat = GetComponentInParent<CombatController>();
        if (statController == null)
            statController = GetComponentInParent<PlayerStatController>();
        if (entryController == null)
            entryController = GetComponentInParent<CombatEntryController>();
        if (healthController == null)
            healthController = GetComponentInParent<HitEffectController>();
    }

    private void BindCombatEvents(CombatEventHub hub)
    {
        if (_boundEvents == hub)
            return;

        if (_boundEvents != null)
        {
            _boundEvents.ActionHit -= OnActionHit;
            _boundEvents.TookHit -= OnTookHit;
            _boundEvents.BlockSuccess -= OnBlockSuccess;
            _boundEvents.ParrySuccess -= OnParrySuccess;
        }

        _boundEvents = hub;
        if (_boundEvents == null)
            return;

        _boundEvents.ActionHit += OnActionHit;
        _boundEvents.TookHit += OnTookHit;
        _boundEvents.BlockSuccess += OnBlockSuccess;
        _boundEvents.ParrySuccess += OnParrySuccess;
    }

    private void BindStatController(PlayerStatController controller)
    {
        if (_boundStatController == controller)
            return;

        if (_boundStatController != null)
            _boundStatController.StatsChanged -= OnStatsChanged;

        _boundStatController = controller;
        if (_boundStatController != null)
            _boundStatController.StatsChanged += OnStatsChanged;
    }

    private void OnStatsChanged()
    {
        ReconcileToStatLimits(CombatResourceChangeReason.StatRefresh);
    }

    private void OnActionHit(HitEvent hit)
    {
        GainManaChargeFromPointRate(
            ResolveEnergyGainRate(hit),
            CombatResourceChangeReason.ActionHit);
    }

    private void OnTookHit(HitEvent _)
    {
        GainManaChargeFromPointRate(
            ResolveEnergyGainRate(),
            CombatResourceChangeReason.TookHit);
    }

    private void OnBlockSuccess(BlockEvent _)
    {
        GainManaChargeFromPointRate(
            ResolveEnergyGainRate(),
            CombatResourceChangeReason.BlockSuccess);
    }

    private void OnParrySuccess(ParryEvent _)
    {
        GainManaChargeFromPointRate(
            ResolveEnergyGainRate(),
            CombatResourceChangeReason.ParrySuccess);
    }

    private bool TrySpendHealth(float amount, CombatResourceChangeReason reason)
    {
        if (healthController == null)
            return false;

        float previousHealth = healthController.CurrentHealth;
        if (!healthController.TrySpendHealth(amount))
            return false;

        RaiseChanged(ResourceId.Health, previousHealth, healthController.CurrentHealth, reason);
        return true;
    }

    private bool TrySpendManaCharge(float amount, CombatResourceChangeReason reason)
    {
        if (_manaCharge < amount)
            return false;

        int previousPoint = ManaPoint;
        SetManaCharge(_manaCharge - amount, previousPoint, reason, raiseEvents: true);
        return true;
    }

    private bool TrySpendManaPoint(int amount, CombatResourceChangeReason reason)
    {
        if (amount <= 0)
            return true;
        if (ManaPoint < amount)
            return false;

        float pointValue = GetManaPointValue();
        return TrySpendManaCharge(amount * pointValue, reason);
    }

    private float GetEnergyGainRate()
    {
        return statController != null ? statController.GetValue(ActorStatId.EnergyGainRate) : 0f;
    }

    private float ResolveEnergyGainRate()
    {
        if (entryController == null)
            return GetEnergyGainRate();

        return entryController.GetResolvedStatValue(ActorStatId.EnergyGainRate, entryController.BuildQuery(combat));
    }

    private float ResolveEnergyGainRate(HitEvent hit)
    {
        if (entryController == null)
            return GetEnergyGainRate();

        return entryController.GetResolvedStatValue(ActorStatId.EnergyGainRate, entryController.BuildQuery(hit));
    }

    private int GetManaPointMax()
    {
        int maxPoint = statController != null ? statController.GetRoundedValue(ActorStatId.ManaPointMax) : 0;
        return Mathf.Max(0, maxPoint);
    }

    private float GetManaPointValue()
    {
        float threshold = statController != null ? statController.GetValue(ActorStatId.ManaChargeThreshold) : 100f;
        return Mathf.Max(1f, threshold);
    }

    private float GainManaChargeFromPointRate(float pointRate, CombatResourceChangeReason reason)
    {
        float safeRate = Mathf.Max(0f, pointRate);
        if (safeRate <= 0f)
            return 0f;

        return GainManaCharge(GetManaPointValue() * safeRate, reason, scaleWithEnergyGainRate: false);
    }

    private float GetMaxManaCharge()
    {
        return GetMaxManaCharge(GetManaPointMax(), GetManaPointValue());
    }

    private static float GetMaxManaCharge(int maxPoint, float pointValue)
    {
        return Mathf.Max(0, maxPoint) * Mathf.Max(1f, pointValue);
    }

    private void SetManaCharge(
        float newManaCharge,
        int previousPoint,
        CombatResourceChangeReason reason,
        bool raiseEvents)
    {
        float previousCharge = _manaCharge;
        int maxPoint = GetManaPointMax();
        float pointValue = GetManaPointValue();

        _manaCharge = ClampManaCharge(newManaCharge, maxPoint, pointValue);
        _cachedManaPointMax = maxPoint;
        _cachedManaPointValue = pointValue;

        if (raiseEvents && !Mathf.Approximately(previousCharge, _manaCharge))
            RaiseChanged(ResourceId.ManaCharge, previousCharge, _manaCharge, reason);

        int newPoint = GetDerivedManaPointCount(_manaCharge, maxPoint, pointValue);
        if (raiseEvents && previousPoint != newPoint)
            RaiseChanged(ResourceId.ManaPoint, previousPoint, newPoint, reason);
    }

    private static float ClampManaCharge(float value, int maxPoint, float pointValue)
    {
        return Mathf.Clamp(value, 0f, GetMaxManaCharge(maxPoint, pointValue));
    }

    private static int GetDerivedManaPointCount(float manaCharge, int maxPoint, float pointValue)
    {
        if (maxPoint <= 0)
            return 0;

        float safePointValue = Mathf.Max(1f, pointValue);
        int pointCount = Mathf.FloorToInt(Mathf.Max(0f, manaCharge) / safePointValue);
        return Mathf.Clamp(pointCount, 0, maxPoint);
    }

    private void RaiseChanged(ResourceId resourceId, float previousValue, float newValue, CombatResourceChangeReason reason)
    {
        if (Mathf.Approximately(previousValue, newValue))
            return;

        ResourceChanged?.Invoke(new CombatResourceChangedEvent(resourceId, previousValue, newValue, reason));
    }
}
