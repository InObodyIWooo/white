using System;
using UnityEngine;

public enum CombatEntrySourceKind
{
    Equipment = 0,
    RunPickup = 1,
    SkillAffix = 2,
    PassiveUnlock = 3,
    Custom = 4
}

public enum CombatEntryScopeKind
{
    PlayerGlobal = 0,
    SkillAny = 1,
    SkillById = 2,
    SkillSlot = 3,
    ActionById = 4,
    ActionTag = 5,
    PhaseTag = 6
}

[Serializable]
public struct CombatEntryScope
{
    public CombatEntryScopeKind kind;
    public string skillId;
    public CombatSkillSlot skillSlot;
    public string actionId;
    public CombatTag tag;
}

[CreateAssetMenu(menuName = "Game/Combat/Entry")]
public sealed class CombatEntrySO : ScriptableObject
{
    public string entryId = "Entry";
    [TextArea(2, 4)] public string description;
    public CombatEntrySourceKind sourceKind = CombatEntrySourceKind.Custom;
    public CombatEntryScope scope = new CombatEntryScope
    {
        kind = CombatEntryScopeKind.PlayerGlobal,
        skillSlot = CombatSkillSlot.None
    };
    public ActorStatModifierDefinition[] statModifiers;
    public ElementalEffectDefinition[] elementalEffects;
    public SkillFeatureSO[] grantedSkillFeatures;
    public CombatTraitSO[] grantedTraits;
}

[Serializable]
public struct CombatBoundEntry
{
    public CombatEntrySO entry;
    public CombatSkillSO ownerSkill;
    public CombatComboSO ownerCombo;
    public CombatActionSO action;
    public int phaseIndex;

    public bool IsValid => entry != null && action != null;
    public bool IsPhaseBound => phaseIndex >= 0;

    public bool Matches(in CombatEntryQuery query)
    {
        if (!IsValid || query.Action != action)
            return false;

        if (ownerSkill != null && query.Skill != ownerSkill)
            return false;

        if (ownerCombo != null && query.Combo != ownerCombo)
            return false;

        if (phaseIndex < 0)
            return true;

        if (query.Phase == null || !action.IsValidPhaseIndex(phaseIndex))
            return false;

        return ReferenceEquals(query.Phase, action.GetPhase(phaseIndex));
    }

    public static CombatBoundEntry CreateAction(
        CombatActionSO action,
        CombatEntrySO entry,
        CombatSkillSO ownerSkill = null,
        CombatComboSO ownerCombo = null)
    {
        return new CombatBoundEntry
        {
            entry = entry,
            ownerSkill = ownerSkill,
            ownerCombo = ownerCombo,
            action = action,
            phaseIndex = -1
        };
    }

    public static CombatBoundEntry CreatePhase(
        CombatActionSO action,
        int phaseIndex,
        CombatEntrySO entry,
        CombatSkillSO ownerSkill = null,
        CombatComboSO ownerCombo = null)
    {
        return new CombatBoundEntry
        {
            entry = entry,
            ownerSkill = ownerSkill,
            ownerCombo = ownerCombo,
            action = action,
            phaseIndex = phaseIndex
        };
    }
}

public readonly struct CombatEntryQuery
{
    public readonly CombatController Combat;
    public readonly CombatSkillSO Skill;
    public readonly CombatComboSO Combo;
    public readonly CombatSkillSlot SkillSlot;
    public readonly CombatActionSO Action;
    public readonly CombatActionPhase Phase;

    public CombatEntryQuery(
        CombatController combat,
        CombatSkillSO skill,
        CombatComboSO combo,
        CombatSkillSlot skillSlot,
        CombatActionSO action,
        CombatActionPhase phase)
    {
        Combat = combat;
        Skill = skill;
        Combo = combo;
        SkillSlot = skillSlot;
        Action = action;
        Phase = phase;
    }
}

public readonly struct GrantedSkillFeatureBinding
{
    public readonly SkillFeatureSO Feature;
    public readonly CombatEntrySO SourceEntry;
    public readonly CombatActionSO BoundAction;
    public readonly int BoundPhaseIndex;

    public bool IsValid => Feature != null;
    public bool IsActionBound => BoundAction != null;
    public bool IsPhaseBound => BoundPhaseIndex >= 0;

    public GrantedSkillFeatureBinding(
        SkillFeatureSO feature,
        CombatEntrySO sourceEntry = null,
        CombatActionSO boundAction = null,
        int boundPhaseIndex = -1)
    {
        Feature = feature;
        SourceEntry = sourceEntry;
        BoundAction = boundAction;
        BoundPhaseIndex = boundPhaseIndex;
    }
}

public static class CombatEntryScopeUtility
{
    public static bool Matches(in CombatEntryScope scope, in CombatEntryQuery query)
    {
        switch (scope.kind)
        {
            case CombatEntryScopeKind.PlayerGlobal:
                return true;

            case CombatEntryScopeKind.SkillAny:
                return query.Skill != null || query.SkillSlot != CombatSkillSlot.None;

            case CombatEntryScopeKind.SkillById:
                return string.Equals(
                    NormalizeId(scope.skillId),
                    ResolveSkillId(query.Skill),
                    StringComparison.Ordinal);

            case CombatEntryScopeKind.SkillSlot:
                return scope.skillSlot != CombatSkillSlot.None &&
                       query.SkillSlot == scope.skillSlot;

            case CombatEntryScopeKind.ActionById:
                return string.Equals(
                    NormalizeId(scope.actionId),
                    ResolveActionId(query.Action),
                    StringComparison.Ordinal);

            case CombatEntryScopeKind.ActionTag:
                return HasTag(query.Action != null ? query.Action.tags : null, scope.tag);

            case CombatEntryScopeKind.PhaseTag:
                return HasTag(query.Phase != null ? query.Phase.tags : null, scope.tag);

            default:
                return false;
        }
    }

    public static string NormalizeId(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
    }

    private static string ResolveSkillId(CombatSkillSO skill)
    {
        if (skill == null)
            return string.Empty;

        string skillId = NormalizeId(skill.skillId);
        if (!string.IsNullOrEmpty(skillId))
            return skillId;

        return NormalizeId(skill.name);
    }

    private static string ResolveActionId(CombatActionSO action)
    {
        if (action == null)
            return string.Empty;

        string actionId = NormalizeId(action.actionId);
        if (!string.IsNullOrEmpty(actionId))
            return actionId;

        return NormalizeId(action.name);
    }

    private static bool HasTag(CombatTag[] tags, CombatTag tag)
    {
        if (tags == null || tags.Length == 0)
            return false;

        for (int i = 0; i < tags.Length; i++)
        {
            if (tags[i] == tag)
                return true;
        }

        return false;
    }
}
