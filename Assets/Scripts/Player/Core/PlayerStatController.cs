using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerStatController : MonoBehaviour
{
    private static readonly ActorStatId[] TrackedActorStats = (ActorStatId[])Enum.GetValues(typeof(ActorStatId));

    [SerializeField] private PlayerController playerController;

    public event Action StatsChanged;
    public event Action<PlayerStatModifierId, float, float> StatValueChanged;
    public event Action<ActorStatId, float, float> ActorStatValueChanged;

    public PlayerController Player => playerController;
    public float MaxHealth => GetValue(ActorStatId.MaxHealth);

    private readonly PlayerRuntimeStats _resolvedStats = new PlayerRuntimeStats();
    private readonly Dictionary<string, List<ActorStatModifier>> _modifierSources = new(StringComparer.Ordinal);
    private readonly Dictionary<ActorStatId, float> _resolvedActorStats = new();

    private float _appliedBaseMaxHealth = -1f;

    public void Initialize(PlayerController owner)
    {
        if (owner != null)
            playerController = owner;

        RebuildResolvedStats(notifyStateChanged: true);
    }

    public void SetPlayerController(PlayerController owner)
    {
        if (playerController == owner)
            return;

        playerController = owner;
        _appliedBaseMaxHealth = -1f;
        RebuildResolvedStats(notifyStateChanged: true);
    }

    public void RefreshBaseStats()
    {
        RebuildResolvedStats(notifyStateChanged: true);
    }

    public void SetModifierSource(string sourceId, IReadOnlyList<PlayerStatModifier> modifiers)
    {
        string normalizedSourceId = NormalizeSourceId(sourceId);
        if (string.IsNullOrEmpty(normalizedSourceId))
            return;

        if (modifiers == null || modifiers.Count == 0)
        {
            RemoveModifierSource(normalizedSourceId);
            return;
        }

        var converted = new List<ActorStatModifier>(modifiers.Count);
        for (int i = 0; i < modifiers.Count; i++)
        {
            PlayerStatModifier modifier = modifiers[i];
            converted.Add(new ActorStatModifier(
                ActorStatIdUtility.ToActorStatId(modifier.StatId),
                ActorStatModifierOperation.AddFlat,
                modifier.Value));
        }

        SetActorModifierSource(normalizedSourceId, converted);
    }

    public void SetActorModifierSource(string sourceId, IReadOnlyList<ActorStatModifier> modifiers)
    {
        string normalizedSourceId = NormalizeSourceId(sourceId);
        if (string.IsNullOrEmpty(normalizedSourceId))
            return;

        if (modifiers == null || modifiers.Count == 0)
        {
            RemoveModifierSource(normalizedSourceId);
            return;
        }

        var copy = new List<ActorStatModifier>(modifiers.Count);
        for (int i = 0; i < modifiers.Count; i++)
            copy.Add(modifiers[i]);

        _modifierSources[normalizedSourceId] = copy;
        RebuildResolvedStats(notifyStateChanged: true);
    }

    public void RemoveModifierSource(string sourceId)
    {
        string normalizedSourceId = NormalizeSourceId(sourceId);
        if (string.IsNullOrEmpty(normalizedSourceId))
            return;

        if (_modifierSources.Remove(normalizedSourceId))
            RebuildResolvedStats(notifyStateChanged: true);
    }

    public float GetValue(PlayerStatModifierId statId)
    {
        return GetValue(ActorStatIdUtility.ToActorStatId(statId));
    }

    public float GetValue(ActorStatId statId)
    {
        if (_resolvedActorStats.TryGetValue(statId, out float value))
            return value;

        return ActorStatIdUtility.ClampValue(statId, 0f);
    }

    public int GetRoundedValue(ActorStatId statId)
    {
        return Mathf.RoundToInt(GetValue(statId));
    }

    public PlayerRuntimeStats CreateSnapshot()
    {
        var snapshot = new PlayerRuntimeStats();
        snapshot.CopyFrom(_resolvedStats);
        return snapshot;
    }

    private void RebuildResolvedStats(bool notifyStateChanged)
    {
        var previousValues = new Dictionary<ActorStatId, float>(_resolvedActorStats);
        PlayerConfigSO config = playerController != null ? playerController.ConfigAsset : null;
        PlayerMutableStatConfigSO statConfig = playerController != null ? playerController.StatConfigAsset : null;

        PlayerRuntimeStats baseRuntimeStats = PlayerRuntimeStats.FromSources(config, statConfig);
        _resolvedStats.CopyFrom(baseRuntimeStats);
        _resolvedActorStats.Clear();

        for (int i = 0; i < TrackedActorStats.Length; i++)
        {
            ActorStatId statId = TrackedActorStats[i];
            float baseValue = ResolveBaseValue(statId, statConfig, baseRuntimeStats);
            float resolvedValue = ResolveModifiedValue(statId, baseValue);
            _resolvedActorStats[statId] = resolvedValue;
        }

        _resolvedStats.RunSpeed = GetValue(ActorStatId.RunSpeed);
        _resolvedStats.DashSpeed = GetValue(ActorStatId.DashSpeed);

        float baseMaxHealth = ResolveBaseValue(ActorStatId.MaxHealth, statConfig, baseRuntimeStats);
        ApplyToBoundPlayer(baseMaxHealth);

        if (!notifyStateChanged)
            return;

        EmitChangedStats(previousValues);
        StatsChanged?.Invoke();
    }

    private void ApplyToBoundPlayer(float baseMaxHealth)
    {
        if (playerController == null)
            return;

        if (playerController.Context != null)
            playerController.Context.Stats.CopyFrom(_resolvedStats);

        HitEffectController hitEffects = playerController.HitEffects;
        if (hitEffects == null)
            return;

        if (!Mathf.Approximately(_appliedBaseMaxHealth, baseMaxHealth))
        {
            hitEffects.SetBaseMaxHealth(baseMaxHealth, refillCurrentHealth: false);
            _appliedBaseMaxHealth = baseMaxHealth;
        }

        hitEffects.SetMaxHealth(GetValue(ActorStatId.MaxHealth), preserveCurrentRatio: true);
    }

    private void EmitChangedStats(Dictionary<ActorStatId, float> previousValues)
    {
        for (int i = 0; i < TrackedActorStats.Length; i++)
        {
            ActorStatId statId = TrackedActorStats[i];
            previousValues.TryGetValue(statId, out float previousValue);
            float newValue = GetValue(statId);
            if (Mathf.Approximately(previousValue, newValue))
                continue;

            ActorStatValueChanged?.Invoke(statId, previousValue, newValue);
            if (ActorStatIdUtility.TryToLegacyStatId(statId, out PlayerStatModifierId legacyStatId))
                StatValueChanged?.Invoke(legacyStatId, previousValue, newValue);
        }
    }

    private float ResolveModifiedValue(ActorStatId statId, float baseValue)
    {
        float addFlat = 0f;
        float addPercentBase = 0f;
        float multiplier = 1f;
        float overrideValue = 0f;
        bool hasOverride = false;

        foreach (KeyValuePair<string, List<ActorStatModifier>> source in _modifierSources)
        {
            List<ActorStatModifier> modifiers = source.Value;
            if (modifiers == null)
                continue;

            for (int i = 0; i < modifiers.Count; i++)
            {
                ActorStatModifier modifier = modifiers[i];
                if (modifier.StatId != statId)
                    continue;

                switch (modifier.Operation)
                {
                    case ActorStatModifierOperation.AddFlat:
                        addFlat += modifier.Value;
                        break;

                    case ActorStatModifierOperation.AddPercentBase:
                        addPercentBase += modifier.Value;
                        break;

                    case ActorStatModifierOperation.Multiply:
                        multiplier *= modifier.Value;
                        break;

                    case ActorStatModifierOperation.Override:
                        overrideValue = modifier.Value;
                        hasOverride = true;
                        break;
                }
            }
        }

        float resolved = (baseValue + addFlat + (baseValue * addPercentBase)) * multiplier;
        if (hasOverride)
            resolved = overrideValue;

        return ActorStatIdUtility.ClampValue(statId, resolved);
    }

    private static float ResolveBaseValue(ActorStatId statId, PlayerMutableStatConfigSO statConfig, PlayerRuntimeStats baseRuntimeStats)
    {
        return statId switch
        {
            ActorStatId.MaxHealth => statConfig != null ? Mathf.Max(1f, statConfig.maxHealth) : 100f,
            ActorStatId.RunSpeed => Mathf.Max(0f, baseRuntimeStats != null ? baseRuntimeStats.RunSpeed : 0f),
            ActorStatId.DashSpeed => Mathf.Max(0f, baseRuntimeStats != null ? baseRuntimeStats.DashSpeed : 0f),
            ActorStatId.CritChance => statConfig != null ? Mathf.Clamp01(statConfig.critChance) : 0f,
            ActorStatId.CritDamage => statConfig != null ? Mathf.Max(1f, statConfig.critDamage) : 1.5f,
            ActorStatId.AttackSpeedRate => statConfig != null ? Mathf.Max(0.01f, statConfig.attackSpeedRate) : 1f,
            ActorStatId.ChargeTimeRate => statConfig != null ? Mathf.Max(0.01f, statConfig.chargeTimeRate) : 1f,
            ActorStatId.EnergyGainRate => statConfig != null ? Mathf.Max(0f, statConfig.energyGainRate) : 0f,
            ActorStatId.ManaPointMax => statConfig != null ? Mathf.Max(0f, statConfig.manaPointMax) : 0f,
            ActorStatId.ManaChargeThreshold => statConfig != null ? Mathf.Max(1f, statConfig.manaChargeThreshold) : 100f,
            ActorStatId.LifeStealRate => statConfig != null ? Mathf.Max(0f, statConfig.lifeStealRate) : 0f,
            ActorStatId.FireDamageRate => statConfig != null ? Mathf.Max(0f, statConfig.fireDamageRate) : 0f,
            ActorStatId.ThunderDamageRate => statConfig != null ? Mathf.Max(0f, statConfig.thunderDamageRate) : 0f,
            ActorStatId.IceDamageRate => statConfig != null ? Mathf.Max(0f, statConfig.iceDamageRate) : 0f,
            ActorStatId.BurnDamageRate => statConfig != null ? Mathf.Max(0f, statConfig.burnDamageRate) : 0f,
            ActorStatId.BurnDurationRate => statConfig != null ? Mathf.Max(0.01f, statConfig.burnDurationRate) : 1f,
            ActorStatId.ShockBuildUpRate => statConfig != null ? Mathf.Max(0f, statConfig.shockBuildUpRate) : 0f,
            ActorStatId.ShockTriggerDamageRate => statConfig != null ? Mathf.Max(0f, statConfig.shockTriggerDamageRate) : 0f,
            ActorStatId.FrostBuildUpRate => statConfig != null ? Mathf.Max(0f, statConfig.frostBuildUpRate) : 0f,
            ActorStatId.FreezeDurationRate => statConfig != null ? Mathf.Max(0.01f, statConfig.freezeDurationRate) : 1f,
            ActorStatId.FrostSlowRate => statConfig != null ? Mathf.Max(0f, statConfig.frostSlowRate) : 1f,
            ActorStatId.PoisonBuildUpRate => statConfig != null ? Mathf.Max(0f, statConfig.poisonBuildUpRate) : 0f,
            _ => 0f
        };
    }

    private static string NormalizeSourceId(string sourceId)
    {
        return string.IsNullOrWhiteSpace(sourceId) ? string.Empty : sourceId.Trim();
    }
}
