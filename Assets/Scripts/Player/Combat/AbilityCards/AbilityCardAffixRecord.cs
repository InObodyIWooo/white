using System;
using System.Collections.Generic;

[Serializable]
public struct AbilityCardAffixBindingSite
{
    public AbilityCardAffixBindingScopeKind scopeKind;
    public string actionId;
    public string phaseId;
    public int phaseIndex;
    public bool isBase;
    public bool isAvailable;
    public CombatActionSO action;
    public CombatSkillSO ownerSkill;
    public CombatComboSO ownerCombo;

    public string ActionId => AbilityCardIdUtility.NormalizeId(actionId);
    public string PhaseId => AbilityCardIdUtility.NormalizeId(phaseId);
    public bool IsPhaseBound => scopeKind == AbilityCardAffixBindingScopeKind.Phase && phaseIndex >= 0;
    public bool IsCardBound => scopeKind == AbilityCardAffixBindingScopeKind.Card;

    public static AbilityCardAffixBindingSite CreateCard(bool isBase, bool isAvailable)
    {
        return new AbilityCardAffixBindingSite
        {
            scopeKind = AbilityCardAffixBindingScopeKind.Card,
            phaseIndex = -1,
            isBase = isBase,
            isAvailable = isAvailable
        };
    }

    public static AbilityCardAffixBindingSite Create(in CombatBoundEntry binding, bool isBase, bool isAvailable)
    {
        CombatActionSO action = binding.action;
        string resolvedActionId = action != null && !string.IsNullOrWhiteSpace(action.actionId)
            ? action.actionId
            : action != null
                ? action.name
                : string.Empty;
        string resolvedPhaseId = string.Empty;
        if (binding.IsPhaseBound && action != null && action.IsValidPhaseIndex(binding.phaseIndex))
        {
            CombatActionPhase phase = action.GetPhase(binding.phaseIndex);
            resolvedPhaseId = !string.IsNullOrWhiteSpace(phase.phaseId)
                ? phase.phaseId
                : "Phase " + (binding.phaseIndex + 1);
        }

        return new AbilityCardAffixBindingSite
        {
            scopeKind = binding.IsPhaseBound
                ? AbilityCardAffixBindingScopeKind.Phase
                : AbilityCardAffixBindingScopeKind.Action,
            actionId = resolvedActionId,
            phaseId = resolvedPhaseId,
            phaseIndex = binding.IsPhaseBound ? binding.phaseIndex : -1,
            isBase = isBase,
            isAvailable = isAvailable,
            action = binding.action,
            ownerSkill = binding.ownerSkill,
            ownerCombo = binding.ownerCombo
        };
    }
}

[Serializable]
public sealed class AbilityCardAffixRecord
{
    private readonly List<AbilityCardAffixBindingSite> _bindingSites = new();

    public string affixId = string.Empty;
    public CombatEntrySO entry;
    public bool isBase;
    public bool isAvailable;
    public bool isDiscovered;
    public bool isEquipped;
    public bool isOptionalEquipped;

    public string AffixId => AbilityCardIdUtility.NormalizeId(affixId);
    public CombatEntrySO Entry => entry;
    public IReadOnlyList<AbilityCardAffixBindingSite> BindingSites => _bindingSites;
    public string DisplayName => !string.IsNullOrEmpty(AffixId) ? AffixId : ResolveFallbackName(entry);

    public AbilityCardAffixRecord()
    {
    }

    public AbilityCardAffixRecord(string id, CombatEntrySO combatEntry)
    {
        affixId = AbilityCardIdUtility.NormalizeId(id);
        entry = combatEntry;
    }

    public void AddBinding(in CombatBoundEntry binding)
    {
        AddBindingSite(AbilityCardAffixBindingSite.Create(binding, isBase: false, isAvailable: false));
    }

    public void AddBindingSite(in AbilityCardAffixBindingSite site)
    {
        for (int i = 0; i < _bindingSites.Count; i++)
        {
            AbilityCardAffixBindingSite existing = _bindingSites[i];
            if (existing.scopeKind == site.scopeKind &&
                existing.action == site.action &&
                existing.ownerSkill == site.ownerSkill &&
                existing.ownerCombo == site.ownerCombo &&
                string.Equals(existing.ActionId, site.ActionId, StringComparison.Ordinal) &&
                string.Equals(existing.PhaseId, site.PhaseId, StringComparison.Ordinal) &&
                existing.phaseIndex == site.phaseIndex)
            {
                existing.isBase |= site.isBase;
                existing.isAvailable |= site.isAvailable;
                if (existing.action == null)
                    existing.action = site.action;
                if (existing.ownerSkill == null)
                    existing.ownerSkill = site.ownerSkill;
                if (existing.ownerCombo == null)
                    existing.ownerCombo = site.ownerCombo;
                _bindingSites[i] = existing;
                return;
            }
        }

        _bindingSites.Add(site);
    }

    public AbilityCardAffixRecord Clone()
    {
        var clone = new AbilityCardAffixRecord(affixId, entry)
        {
            isBase = isBase,
            isAvailable = isAvailable,
            isDiscovered = isDiscovered,
            isEquipped = isEquipped,
            isOptionalEquipped = isOptionalEquipped
        };

        for (int i = 0; i < _bindingSites.Count; i++)
            clone._bindingSites.Add(_bindingSites[i]);

        return clone;
    }

    public static AbilityCardAffixRecord CreateStandalone(
        CombatEntrySO combatEntry,
        bool discovered = true,
        bool equipped = false)
    {
        string id = ResolveFallbackName(combatEntry);
        return new AbilityCardAffixRecord(id, combatEntry)
        {
            isAvailable = true,
            isDiscovered = discovered,
            isEquipped = equipped,
            isOptionalEquipped = equipped
        };
    }

    private static string ResolveFallbackName(CombatEntrySO combatEntry)
    {
        if (combatEntry == null)
            return string.Empty;

        string normalized = AbilityCardIdUtility.NormalizeId(combatEntry.entryId);
        if (!string.IsNullOrEmpty(normalized))
            return normalized;

        return AbilityCardIdUtility.NormalizeId(combatEntry.name);
    }
}
