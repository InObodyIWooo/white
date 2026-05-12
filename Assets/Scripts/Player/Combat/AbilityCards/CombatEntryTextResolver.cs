using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

public static class CombatEntryTextResolver
{
    public static string ResolveAffixName(
        AbilityCardAffixRecord record,
        CombatEntryTextConfigSO config,
        bool revealUnknown = true)
    {
        if (record == null)
            return ResolveUnknownName(config);
        if (!revealUnknown && !record.isDiscovered)
            return ResolveUnknownName(config);

        string displayName = record.DisplayName;
        if (!string.IsNullOrEmpty(displayName))
            return displayName;

        return ResolveUnknownName(config);
    }

    public static string ResolveAffixDescription(
        AbilityCardAffixRecord record,
        CombatEntryTextConfigSO config,
        bool revealUnknown = true)
    {
        if (record == null)
            return ResolveUnknownDescription(config);
        if (!revealUnknown && !record.isDiscovered)
            return ResolveUnknownDescription(config);

        string effectText = ResolveEffectText(record.Entry, config);
        string scopeText = ResolveScopeText(record, config);
        if (string.IsNullOrEmpty(scopeText))
            return effectText;
        if (string.IsNullOrEmpty(effectText))
            return scopeText;
        return scopeText + " " + effectText;
    }

    public static string ResolveEffectText(CombatEntrySO entry, CombatEntryTextConfigSO config)
    {
        if (entry == null)
            return ResolveUnknownDescription(config);

        var parts = new List<string>(4);

        ActorStatModifierDefinition[] modifiers = entry.statModifiers;
        if (modifiers != null && modifiers.Length > 0)
        {
            var builder = new StringBuilder();
            for (int i = 0; i < modifiers.Length; i++)
            {
                if (i > 0)
                    builder.Append(" / ");
                builder.Append(ResolveStatModifierText(modifiers[i], config));
            }

            parts.Add(builder.ToString());
        }

        ElementalEffectDefinition[] elementalEffects = entry.elementalEffects;
        if (elementalEffects != null && elementalEffects.Length > 0)
        {
            for (int i = 0; i < elementalEffects.Length; i++)
            {
                ElementalEffectDefinition effect = elementalEffects[i];
                if (!effect.HasMeaningfulValue)
                    continue;

                parts.Add(ResolveElementalEffectTextSafe(effect, config));
            }
        }

        if (parts.Count > 0)
            return string.Join(" / ", parts);

        int featureCount = entry.grantedSkillFeatures != null ? entry.grantedSkillFeatures.Length : 0;
        int traitCount = entry.grantedTraits != null ? entry.grantedTraits.Length : 0;
        if (featureCount > 0 || traitCount > 0)
        {
            parts.Clear();
            if (featureCount > 0)
                parts.Add("Skill Feature +" + featureCount.ToString(CultureInfo.InvariantCulture));
            if (traitCount > 0)
                parts.Add("Trait +" + traitCount.ToString(CultureInfo.InvariantCulture));
            return string.Join(" / ", parts);
        }

        if (!string.IsNullOrWhiteSpace(entry.description))
            return entry.description.Trim();

        string fallbackId = AbilityCardIdUtility.NormalizeId(entry.entryId);
        if (!string.IsNullOrEmpty(fallbackId))
            return fallbackId;

        return ResolveUnknownDescription(config);
    }

    public static string ResolveStatModifierText(
        in ActorStatModifierDefinition modifier,
        CombatEntryTextConfigSO config)
    {
        CombatEntryStatTextConfig statConfig;
        CombatEntryOperationTextConfig operationConfig;
        if (config != null)
        {
            config.TryResolveStat(modifier.statId, out statConfig);
            config.TryResolveOperation(modifier.operation, out operationConfig);
        }
        else
        {
            statConfig = new CombatEntryStatTextConfig
            {
                statId = modifier.statId,
                label = modifier.statId.ToString(),
                color = Color.white
            };
            operationConfig = new CombatEntryOperationTextConfig
            {
                operation = modifier.operation,
                label = modifier.operation switch
                {
                    ActorStatModifierOperation.AddFlat => "+",
                    ActorStatModifierOperation.AddPercentBase => "+",
                    ActorStatModifierOperation.Multiply => "x",
                    ActorStatModifierOperation.Override => "=",
                    _ => string.Empty
                },
                color = Color.white,
                multiplyValueBy100 = modifier.operation == ActorStatModifierOperation.AddPercentBase,
                alwaysShowSign = modifier.operation != ActorStatModifierOperation.Multiply &&
                                 modifier.operation != ActorStatModifierOperation.Override,
                numberFormat = "0.##",
                suffix = modifier.operation == ActorStatModifierOperation.AddPercentBase ? "%" : string.Empty
            };
        }

        bool useRichText = config != null && config.useRichText;
        string statLabel = ApplyColor(statConfig.label, statConfig.color, useRichText);
        string opLabel = ApplyColor(operationConfig.label, operationConfig.color, useRichText);
        string valueLabel = ApplyColor(
            FormatValue(modifier.value, operationConfig),
            config != null ? config.defaultValueColor : Color.white,
            useRichText);

        return statLabel + " " + opLabel + valueLabel;
    }

    public static string ResolveElementalEffectText(
        in ElementalEffectDefinition effect,
        CombatEntryTextConfigSO config)
    {
        return ResolveElementalEffectTextSafe(effect, config);
#if false
        CombatEntryElementTextConfig elementConfig;
        if (config != null)
            config.TryResolveElement(effect.elementType, out elementConfig);
        else
        {
            elementConfig = new CombatEntryElementTextConfig
            {
                elementType = effect.elementType,
                label = effect.elementType switch
                {
                    ElementType.Fire => "火焰",
                    ElementType.Thunder => "雷电",
                    ElementType.Ice => "冰冻",
                    _ => effect.elementType.ToString()
                },
                color = Color.white
            };
        }

        bool useRichText = IsRichTextEnabled(config);
        string label = ApplyColor(elementConfig.label, elementConfig.color, useRichText);

        return effect.elementType switch
        {
            ElementType.Fire => string.Format(
                CultureInfo.InvariantCulture,
                "{0} 每{1:0.##}秒造成{2:0.##}伤害，持续{3:0.##}秒",
                label,
                Mathf.Max(0.01f, effect.burnTickInterval),
                Mathf.Max(0f, effect.burnDamagePerTick),
                Mathf.Max(0f, effect.burnDuration)),
            ElementType.Thunder => string.Format(
                CultureInfo.InvariantCulture,
                "{0} 累积{1:0.##}，触发伤害{2:0.##}",
                label,
                Mathf.Max(0f, effect.shockBuildUp),
                Mathf.Max(0f, effect.shockTriggerDamage)),
            ElementType.Ice => string.Format(
                CultureInfo.InvariantCulture,
                "{0} 累积{1:0.##}",
                label,
                Mathf.Max(0f, effect.frostBuildUp)),
            _ => label
        };
#endif
    }

    public static string ResolveScopeText(AbilityCardAffixRecord record, CombatEntryTextConfigSO config)
    {
        if (record == null)
            return string.Empty;

        if (TryResolveSingleBindingSite(record.BindingSites, out AbilityCardAffixBindingSite site))
        {
            if (site.IsCardBound)
            {
                string label = config != null && !string.IsNullOrWhiteSpace(config.defaultCardScopeLabel)
                    ? config.defaultCardScopeLabel.Trim()
                    : "All Actions";
                return ApplyColor(label, ResolveScopeColor(config), IsRichTextEnabled(config));
            }

            if (site.IsPhaseBound && !string.IsNullOrEmpty(site.PhaseId))
                return ApplyColor(site.ActionId + " " + site.PhaseId, ResolveScopeColor(config), IsRichTextEnabled(config));
            if (!string.IsNullOrEmpty(site.ActionId))
                return ApplyColor(site.ActionId, ResolveScopeColor(config), IsRichTextEnabled(config));
        }

        CombatEntrySO entry = record.Entry;
        if (entry == null)
            return string.Empty;

        if (entry.scope.kind == CombatEntryScopeKind.PlayerGlobal)
        {
            string label = config != null && !string.IsNullOrWhiteSpace(config.defaultPlayerGlobalLabel)
                ? config.defaultPlayerGlobalLabel.Trim()
                : "Global";
            return ApplyColor(label, ResolveScopeColor(config), IsRichTextEnabled(config));
        }

        return string.Empty;
    }

    private static bool TryResolveSingleBindingSite(
        IReadOnlyList<AbilityCardAffixBindingSite> bindings,
        out AbilityCardAffixBindingSite site)
    {
        site = default;
        if (bindings == null || bindings.Count == 0)
            return false;

        site = bindings[0];
        for (int i = 1; i < bindings.Count; i++)
        {
            AbilityCardAffixBindingSite next = bindings[i];
            if (site.scopeKind != next.scopeKind ||
                !string.Equals(site.ActionId, next.ActionId, StringComparison.Ordinal) ||
                !string.Equals(site.PhaseId, next.PhaseId, StringComparison.Ordinal) ||
                site.phaseIndex != next.phaseIndex)
            {
                return false;
            }
        }

        return true;
    }

    private static string FormatValue(float rawValue, in CombatEntryOperationTextConfig operationConfig)
    {
        float value = operationConfig.multiplyValueBy100 ? rawValue * 100f : rawValue;
        string format = string.IsNullOrWhiteSpace(operationConfig.numberFormat) ? "0.##" : operationConfig.numberFormat;
        string numeric = value.ToString(format, CultureInfo.InvariantCulture);
        bool labelAlreadySuppliesSign = operationConfig.label == "+" || operationConfig.label == "-";
        if (operationConfig.alwaysShowSign &&
            !labelAlreadySuppliesSign &&
            value > 0f &&
            !numeric.StartsWith("+", StringComparison.Ordinal))
        {
            numeric = "+" + numeric;
        }

        string suffix = operationConfig.suffix ?? string.Empty;
        return numeric + suffix;
    }

    private static string ResolveUnknownName(CombatEntryTextConfigSO config)
    {
        return config != null && !string.IsNullOrWhiteSpace(config.unknownAffixName)
            ? config.unknownAffixName.Trim()
            : "???";
    }

    private static string ResolveUnknownDescription(CombatEntryTextConfigSO config)
    {
        return config != null && !string.IsNullOrWhiteSpace(config.unknownAffixDescription)
            ? config.unknownAffixDescription.Trim()
            : "???";
    }

    private static Color ResolveScopeColor(CombatEntryTextConfigSO config)
    {
        return config != null ? config.defaultScopeColor : Color.white;
    }

    private static bool IsRichTextEnabled(CombatEntryTextConfigSO config)
    {
        return config != null && config.useRichText;
    }

    private static string ApplyColor(string value, Color color, bool useRichText)
    {
        if (!useRichText || string.IsNullOrEmpty(value))
            return value ?? string.Empty;

        return $"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{value}</color>";
    }

    private static string ResolveElementalEffectTextSafe(
        in ElementalEffectDefinition effect,
        CombatEntryTextConfigSO config)
    {
        CombatEntryElementTextConfig elementConfig;
        if (config != null)
        {
            config.TryResolveElement(effect.elementType, out elementConfig);
        }
        else
        {
            elementConfig = new CombatEntryElementTextConfig
            {
                elementType = effect.elementType,
                label = effect.elementType switch
                {
                    ElementType.Fire => "\u706b\u7130",
                    ElementType.Thunder => "\u96f7\u7535",
                    ElementType.Ice => "\u51b0\u51bb",
                    _ => effect.elementType.ToString()
                },
                color = Color.white
            };
        }

        bool useRichText = IsRichTextEnabled(config);
        string label = ApplyColor(elementConfig.label, elementConfig.color, useRichText);

        return effect.elementType switch
        {
            ElementType.Fire => string.Format(
                CultureInfo.InvariantCulture,
                "{0} \u6bcf{1:0.##}\u79d2\u9020\u6210{2:0.##}\u4f24\u5bb3\uff0c\u6301\u7eed{3:0.##}\u79d2",
                label,
                Mathf.Max(0.01f, effect.burnTickInterval),
                Mathf.Max(0f, effect.burnDamagePerTick),
                Mathf.Max(0f, effect.burnDuration)),
            ElementType.Thunder => string.Format(
                CultureInfo.InvariantCulture,
                "{0} \u7d2f\u79ef{1:0.##}\uff0c\u89e6\u53d1\u4f24\u5bb3{2:0.##}",
                label,
                Mathf.Max(0f, effect.shockBuildUp),
                Mathf.Max(0f, effect.shockTriggerDamage)),
            ElementType.Ice => string.Format(
                CultureInfo.InvariantCulture,
                "{0} \u7d2f\u79ef{1:0.##}",
                label,
                Mathf.Max(0f, effect.frostBuildUp)),
            _ => label
        };
    }
}
