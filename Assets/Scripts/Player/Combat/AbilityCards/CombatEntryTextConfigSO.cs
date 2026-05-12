using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public struct CombatEntryStatTextConfig
{
    public ActorStatId statId;
    public string label;
    public Color color;
}

[Serializable]
public struct CombatEntryOperationTextConfig
{
    public ActorStatModifierOperation operation;
    public string label;
    public Color color;
    public bool multiplyValueBy100;
    public bool alwaysShowSign;
    public string numberFormat;
    public string suffix;
}

[Serializable]
public struct CombatEntryElementTextConfig
{
    public ElementType elementType;
    public string label;
    public Color color;
}

[CreateAssetMenu(menuName = "Game/Combat/Ability Cards/Entry Text Config")]
public sealed class CombatEntryTextConfigSO : ScriptableObject
{
    [Header("General")]
    public string defaultCardScopeLabel = "All Actions";
    public bool useRichText = true;
    public string unknownAffixName = "???";
    public string unknownAffixDescription = "???";
    public string defaultPlayerGlobalLabel = "全局";

    [Header("Colors")]
    public Color defaultScopeColor = Color.white;
    public Color defaultStatColor = Color.white;
    public Color defaultOperationColor = Color.white;
    public Color defaultValueColor = Color.white;

    [Header("Mappings")]
    public CombatEntryStatTextConfig[] statConfigs;
    public CombatEntryOperationTextConfig[] operationConfigs;
    public CombatEntryElementTextConfig[] elementConfigs;

    public bool TryResolveStat(ActorStatId statId, out CombatEntryStatTextConfig config)
    {
        if (statConfigs != null)
        {
            for (int i = 0; i < statConfigs.Length; i++)
            {
                if (statConfigs[i].statId == statId)
                {
                    config = statConfigs[i];
                    return true;
                }
            }
        }

        config = new CombatEntryStatTextConfig
        {
            statId = statId,
            label = statId.ToString(),
            color = defaultStatColor
        };
        return false;
    }

    public bool TryResolveOperation(ActorStatModifierOperation operation, out CombatEntryOperationTextConfig config)
    {
        if (operationConfigs != null)
        {
            for (int i = 0; i < operationConfigs.Length; i++)
            {
                if (operationConfigs[i].operation == operation)
                {
                    config = operationConfigs[i];
                    return true;
                }
            }
        }

        config = new CombatEntryOperationTextConfig
        {
            operation = operation,
            label = ResolveFallbackOperationLabel(operation),
            color = defaultOperationColor,
            multiplyValueBy100 = operation == ActorStatModifierOperation.AddPercentBase,
            alwaysShowSign = operation != ActorStatModifierOperation.Multiply && operation != ActorStatModifierOperation.Override,
            numberFormat = "0.##",
            suffix = operation == ActorStatModifierOperation.AddPercentBase ? "%" : string.Empty
        };
        return false;
    }

    public bool TryResolveElement(ElementType elementType, out CombatEntryElementTextConfig config)
    {
        if (elementConfigs != null)
        {
            for (int i = 0; i < elementConfigs.Length; i++)
            {
                if (elementConfigs[i].elementType == elementType)
                {
                    config = elementConfigs[i];
                    return true;
                }
            }
        }

        config = new CombatEntryElementTextConfig
        {
            elementType = elementType,
            label = ResolveFallbackElementLabel(elementType),
            color = defaultStatColor
        };
        return false;
    }

    private static string ResolveFallbackOperationLabel(ActorStatModifierOperation operation)
    {
        return operation switch
        {
            ActorStatModifierOperation.AddFlat => "+",
            ActorStatModifierOperation.AddPercentBase => "+",
            ActorStatModifierOperation.Multiply => "x",
            ActorStatModifierOperation.Override => "=",
            _ => string.Empty
        };
    }

    private static string ResolveFallbackElementLabel(ElementType elementType)
    {
        return ResolveFallbackElementLabelSafe(elementType);
#if false
        return elementType switch
        {
            ElementType.Fire => "燃烧",
            ElementType.Thunder => "雷击",
            ElementType.Ice => "冰冻",
            _ => elementType.ToString()
        };
#endif
    }

    private static string ResolveFallbackElementLabelSafe(ElementType elementType)
    {
        return elementType switch
        {
            ElementType.Fire => "\u706b\u7130",
            ElementType.Thunder => "\u96f7\u7535",
            ElementType.Ice => "\u51b0\u51bb",
            _ => elementType.ToString()
        };
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        defaultPlayerGlobalLabel = "\u5168\u5c40";
        elementConfigs = MergeDefaultElementConfigs(elementConfigs);
        statConfigs = MergeDefaultStatConfigs(statConfigs);
        operationConfigs = MergeDefaultOperationConfigs(operationConfigs);
    }

    private static CombatEntryElementTextConfig[] MergeDefaultElementConfigs(CombatEntryElementTextConfig[] existing)
    {
        var merged = existing != null
            ? new List<CombatEntryElementTextConfig>(existing)
            : new List<CombatEntryElementTextConfig>(3);

        UpsertElementConfig(merged, ElementType.Fire, "\u706b\u7130", new Color(1f, 0.36f, 0.12f, 1f));
        UpsertElementConfig(merged, ElementType.Thunder, "\u96f7\u7535", new Color(1f, 0.86f, 0.2f, 1f));
        UpsertElementConfig(merged, ElementType.Ice, "\u51b0\u51bb", new Color(0.45f, 0.86f, 1f, 1f));
        return merged.ToArray();
    }

    private static CombatEntryStatTextConfig[] MergeDefaultStatConfigs(CombatEntryStatTextConfig[] existing)
    {
        var merged = existing != null
            ? new List<CombatEntryStatTextConfig>(existing)
            : new List<CombatEntryStatTextConfig>(21);

        CombatEntryStatTextConfig[] defaults = CreateDefaultStatConfigs();
        for (int i = 0; i < defaults.Length; i++)
            UpsertStatConfig(merged, defaults[i].statId, defaults[i].label, defaults[i].color);

        return merged.ToArray();
    }

    private static CombatEntryOperationTextConfig[] MergeDefaultOperationConfigs(CombatEntryOperationTextConfig[] existing)
    {
        var merged = existing != null
            ? new List<CombatEntryOperationTextConfig>(existing)
            : new List<CombatEntryOperationTextConfig>(4);

        CombatEntryOperationTextConfig[] defaults = CreateDefaultOperationConfigs();
        for (int i = 0; i < defaults.Length; i++)
            UpsertOperationConfig(merged, defaults[i]);

        return merged.ToArray();
    }

    private static void UpsertElementConfig(List<CombatEntryElementTextConfig> configs, ElementType elementType, string label, Color color)
    {
        for (int i = 0; i < configs.Count; i++)
        {
            if (configs[i].elementType != elementType)
                continue;

            configs[i] = new CombatEntryElementTextConfig { elementType = elementType, label = label, color = color };
            return;
        }

        configs.Add(new CombatEntryElementTextConfig { elementType = elementType, label = label, color = color });
    }

    private static void UpsertStatConfig(List<CombatEntryStatTextConfig> configs, ActorStatId statId, string label, Color color)
    {
        for (int i = 0; i < configs.Count; i++)
        {
            if (configs[i].statId != statId)
                continue;

            configs[i] = CreateStatConfig(statId, label, color);
            return;
        }

        configs.Add(CreateStatConfig(statId, label, color));
    }

    private static void UpsertOperationConfig(List<CombatEntryOperationTextConfig> configs, CombatEntryOperationTextConfig config)
    {
        for (int i = 0; i < configs.Count; i++)
        {
            if (configs[i].operation != config.operation)
                continue;

            configs[i] = config;
            return;
        }

        configs.Add(config);
    }

    private static CombatEntryElementTextConfig[] CreateDefaultElementConfigs()
    {
        return new[]
        {
            new CombatEntryElementTextConfig { elementType = ElementType.Fire, label = "\u706b\u7130", color = new Color(1f, 0.36f, 0.12f, 1f) },
            new CombatEntryElementTextConfig { elementType = ElementType.Thunder, label = "\u96f7\u7535", color = new Color(1f, 0.86f, 0.2f, 1f) },
            new CombatEntryElementTextConfig { elementType = ElementType.Ice, label = "\u51b0\u51bb", color = new Color(0.45f, 0.86f, 1f, 1f) }
        };
    }

    private static CombatEntryStatTextConfig[] CreateDefaultStatConfigs()
    {
        return new[]
        {
            CreateStatConfig(ActorStatId.MaxHealth, "\u6700\u5927\u751f\u547d", Color.white),
            CreateStatConfig(ActorStatId.RunSpeed, "\u79fb\u52a8\u901f\u5ea6", Color.white),
            CreateStatConfig(ActorStatId.DashSpeed, "\u51b2\u523a\u901f\u5ea6", Color.white),
            CreateStatConfig(ActorStatId.CritChance, "\u66b4\u51fb\u7387", new Color(1f, 0.85f, 0.35f, 1f)),
            CreateStatConfig(ActorStatId.CritDamage, "\u66b4\u51fb\u4f24\u5bb3", new Color(1f, 0.78f, 0.25f, 1f)),
            CreateStatConfig(ActorStatId.AttackSpeedRate, "\u653b\u51fb\u901f\u5ea6", Color.white),
            CreateStatConfig(ActorStatId.ChargeTimeRate, "\u84c4\u529b\u901f\u5ea6", Color.white),
            CreateStatConfig(ActorStatId.EnergyGainRate, "\u80fd\u91cf\u83b7\u53d6", Color.white),
            CreateStatConfig(ActorStatId.ManaPointMax, "\u9b54\u529b\u4e0a\u9650", Color.white),
            CreateStatConfig(ActorStatId.ManaChargeThreshold, "\u9b54\u529b\u9608\u503c", Color.white),
            CreateStatConfig(ActorStatId.LifeStealRate, "\u751f\u547d\u5077\u53d6", Color.white),
            CreateStatConfig(ActorStatId.FireDamageRate, "\u706b\u5c5e\u6027\u4f24\u5bb3", new Color(1f, 0.36f, 0.12f, 1f)),
            CreateStatConfig(ActorStatId.ThunderDamageRate, "\u96f7\u5c5e\u6027\u4f24\u5bb3", new Color(1f, 0.86f, 0.2f, 1f)),
            CreateStatConfig(ActorStatId.IceDamageRate, "\u51b0\u5c5e\u6027\u4f24\u5bb3", new Color(0.45f, 0.86f, 1f, 1f)),
            CreateStatConfig(ActorStatId.BurnDamageRate, "\u71c3\u70e7\u4f24\u5bb3", new Color(1f, 0.36f, 0.12f, 1f)),
            CreateStatConfig(ActorStatId.BurnDurationRate, "\u71c3\u70e7\u6301\u7eed\u65f6\u95f4", new Color(1f, 0.36f, 0.12f, 1f)),
            CreateStatConfig(ActorStatId.ShockBuildUpRate, "\u96f7\u7535\u79ef\u7d2f", new Color(1f, 0.86f, 0.2f, 1f)),
            CreateStatConfig(ActorStatId.ShockTriggerDamageRate, "\u96f7\u51fb\u89e6\u53d1\u4f24\u5bb3", new Color(1f, 0.86f, 0.2f, 1f)),
            CreateStatConfig(ActorStatId.FrostBuildUpRate, "\u51b0\u51bb\u79ef\u7d2f", new Color(0.45f, 0.86f, 1f, 1f)),
            CreateStatConfig(ActorStatId.FreezeDurationRate, "\u51bb\u7ed3\u6301\u7eed\u65f6\u95f4", new Color(0.45f, 0.86f, 1f, 1f)),
            CreateStatConfig(ActorStatId.FrostSlowRate, "\u51b0\u7f13\u5f3a\u5ea6", new Color(0.45f, 0.86f, 1f, 1f))
        };
    }

    private static CombatEntryOperationTextConfig[] CreateDefaultOperationConfigs()
    {
        Color increaseColor = new Color(0.45f, 1f, 0.55f, 1f);
        Color multiplyColor = new Color(0.55f, 0.85f, 1f, 1f);
        Color overrideColor = new Color(1f, 0.9f, 0.45f, 1f);

        return new[]
        {
            CreateOperationConfig(
                ActorStatModifierOperation.AddFlat,
                "+",
                increaseColor,
                multiplyValueBy100: false,
                alwaysShowSign: false,
                numberFormat: "0.##",
                suffix: string.Empty),
            CreateOperationConfig(
                ActorStatModifierOperation.AddPercentBase,
                "+",
                increaseColor,
                multiplyValueBy100: true,
                alwaysShowSign: false,
                numberFormat: "0.##",
                suffix: "%"),
            CreateOperationConfig(
                ActorStatModifierOperation.Multiply,
                "x",
                multiplyColor,
                multiplyValueBy100: false,
                alwaysShowSign: false,
                numberFormat: "0.##",
                suffix: string.Empty),
            CreateOperationConfig(
                ActorStatModifierOperation.Override,
                "=",
                overrideColor,
                multiplyValueBy100: false,
                alwaysShowSign: false,
                numberFormat: "0.##",
                suffix: string.Empty)
        };
    }

    private static CombatEntryStatTextConfig CreateStatConfig(ActorStatId statId, string label, Color color)
    {
        return new CombatEntryStatTextConfig { statId = statId, label = label, color = color };
    }

    private static CombatEntryOperationTextConfig CreateOperationConfig(
        ActorStatModifierOperation operation,
        string label,
        Color color,
        bool multiplyValueBy100,
        bool alwaysShowSign,
        string numberFormat,
        string suffix)
    {
        return new CombatEntryOperationTextConfig
        {
            operation = operation,
            label = label,
            color = color,
            multiplyValueBy100 = multiplyValueBy100,
            alwaysShowSign = alwaysShowSign,
            numberFormat = numberFormat,
            suffix = suffix
        };
    }
#endif
}
