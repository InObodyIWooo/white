
using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Game/Combat/CombatAction")]
public sealed class CombatActionSO : ScriptableObject
{
    public string actionId = "Action";
    [TextArea(2, 4)] 
    public string description;
    public CombatActionType actionType = CombatActionType.Attack;
    public CombatAttackKind attackKind = CombatAttackKind.Light;
    public int animationId = 0;
    public CombatTag[] tags;

    [Header("Rules")]
    public bool allowChain = true;
    [Min(0f)] public float staggerResistance = 0f;
    public CombatActionCondition condition = CombatActionCondition.Any;
    public CombatInputDirection inputDirection = CombatInputDirection.Any;
    public CombatResourceRequirement[] startRequirements;
    public CombatResourceTransaction[] startTransactions;
    public CombatEntrySO[] baseEntries;
    public CombatEntrySO[] availableEntries;

    [Header("Phases")]
    public CombatActionPhase[] phases = { new CombatActionPhase() };

    [Header("Audio")]
    public AudioClip startAudioClip;

    public float staminaCost = 0f;
    public float cooldown = 0f;

    public int PhaseCount => phases != null && phases.Length > 0 ? phases.Length : 1;

    public bool IsValidPhaseIndex(int phaseIndex)
    {
        if (phases == null || phases.Length == 0)
            return phaseIndex == 0;
        return phaseIndex >= 0 && phaseIndex < phases.Length;
    }

    public int ClampPhaseIndex(int phaseIndex)
    {
        if (phases == null || phases.Length == 0)
            return 0;
        return Mathf.Clamp(phaseIndex, 0, phases.Length - 1);
    }

    public CombatActionPhase GetPhase(int phaseIndex)
    {
        if (phases == null || phases.Length == 0)
            return new CombatActionPhase();

        return phases[ClampPhaseIndex(phaseIndex)];
    }

    public void CollectBaseEntryBindings(System.Collections.Generic.List<CombatBoundEntry> output)
    {
        CollectEntryBindings(baseEntries, output, ownerSkill: null, ownerCombo: null, phaseIndex: -1);

        if (phases == null || output == null)
            return;

        for (int i = 0; i < phases.Length; i++)
            phases[i]?.CollectBaseEntryBindings(this, i, output);
    }

    public void CollectAvailableEntryBindings(
        System.Collections.Generic.List<CombatBoundEntry> output,
        CombatSkillSO ownerSkill = null,
        CombatComboSO ownerCombo = null)
    {
        CollectEntryBindings(availableEntries, output, ownerSkill, ownerCombo, phaseIndex: -1);

        if (phases == null || output == null)
            return;

        for (int i = 0; i < phases.Length; i++)
            phases[i]?.CollectAvailableEntryBindings(this, i, output, ownerSkill, ownerCombo);
    }

    private void CollectEntryBindings(
        CombatEntrySO[] entries,
        System.Collections.Generic.List<CombatBoundEntry> output,
        CombatSkillSO ownerSkill,
        CombatComboSO ownerCombo,
        int phaseIndex)
    {
        if (output == null || entries == null || entries.Length == 0)
            return;

        for (int i = 0; i < entries.Length; i++)
        {
            CombatEntrySO entry = entries[i];
            if (entry == null)
                continue;

            output.Add(phaseIndex < 0
                ? CombatBoundEntry.CreateAction(this, entry, ownerSkill, ownerCombo)
                : CombatBoundEntry.CreatePhase(this, phaseIndex, entry, ownerSkill, ownerCombo));
        }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (phases != null && phases.Length > 0)
            return;

        phases = new[] { new CombatActionPhase { phaseId = "Phase 1" } };
    }
#endif
}

[Serializable]
public class CombatActionPhase
{
    public string phaseId = "Phase";
    public CombatTag[] tags;

    [Header("Flow")]
    public CombatPhaseSustainMode sustainMode = CombatPhaseSustainMode.None;
    [Min(0f)] public float sustainDuration = 0f;
    public int onReleasePhase = -1;
    public int onTimeoutPhase = -1;
    public int onFullChargePhase = -1;
    public int defaultPhase = -1;
    public bool requestEndIfNoTarget = true;
    [Min(0f)] public float endEventFallbackTime = 0f;
    public CombatResourceRequirement[] enterRequirements;
    public CombatResourceTransaction[] enterTransactions;
    public CombatResourceTransaction[] sustainTransactions;
    public CombatEntrySO[] baseEntries;
    public CombatEntrySO[] availableEntries;

    [Header("Movement")]
    public CombatMoveMode moveMode = CombatMoveMode.None;
    public CombatMoveApplyMode moveApplyMode = CombatMoveApplyMode.Continuous;
    public Vector2 moveVelocity;
    public float moveDuration = 0f;
    public bool moveUseFacing = true;
    public bool moveUseWindowEvents = false;
    public CombatImpulseXMode impulseXMode = CombatImpulseXMode.Override;
    public bool useMoveCurve = false;
    public AnimationCurve moveCurveX = AnimationCurve.Linear(0f, 1f, 1f, 1f);
    public AnimationCurve moveCurveY = AnimationCurve.Linear(0f, 1f, 1f, 1f);
    public float moveCurveDuration = 0f;

    [Header("Combat")]
    public AttackData attackData;

    [Header("Audio")]
    public AudioClip startAudioClip;
    public AudioClip sustainAudioClip;

    // Legacy compatibility:
    // older assets serialized Charge as enum value 2, which now maps to Timed.
    // When a phase has a full-charge target, treat that legacy value as Charge.
    public CombatPhaseSustainMode GetResolvedSustainMode()
    {
        if (sustainMode == CombatPhaseSustainMode.Timed && onFullChargePhase >= 0)
            return CombatPhaseSustainMode.Charge;

        return sustainMode;
    }

    public void CollectBaseEntryBindings(
        CombatActionSO ownerAction,
        int phaseIndex,
        System.Collections.Generic.List<CombatBoundEntry> output)
    {
        CollectEntryBindings(baseEntries, ownerAction, phaseIndex, output, ownerSkill: null, ownerCombo: null);
    }

    public void CollectAvailableEntryBindings(
        CombatActionSO ownerAction,
        int phaseIndex,
        System.Collections.Generic.List<CombatBoundEntry> output,
        CombatSkillSO ownerSkill,
        CombatComboSO ownerCombo)
    {
        CollectEntryBindings(availableEntries, ownerAction, phaseIndex, output, ownerSkill, ownerCombo);
    }

    private static void CollectEntryBindings(
        CombatEntrySO[] entries,
        CombatActionSO ownerAction,
        int phaseIndex,
        System.Collections.Generic.List<CombatBoundEntry> output,
        CombatSkillSO ownerSkill,
        CombatComboSO ownerCombo)
    {
        if (ownerAction == null || output == null || entries == null || entries.Length == 0)
            return;

        for (int i = 0; i < entries.Length; i++)
        {
            CombatEntrySO entry = entries[i];
            if (entry == null)
                continue;

            output.Add(CombatBoundEntry.CreatePhase(ownerAction, phaseIndex, entry, ownerSkill, ownerCombo));
        }
    }
}

[Serializable]
public struct AttackData
{
    public float damage;
    public float hitstun;
    public float impactPower;
    public DamageType damageType;
    
    public float guardDamage;
    public KnockbackProfileSO knockbackProfile;
    public bool unblockable;
    public bool unparryable;
    public bool disableCritical;
    public StatusType statusType;
    [Min(0f)] public float statusBuildUp;
    public ElementalEffectDefinition[] elementalEffects;
    public float hitstop;
    public float cameraShakePower;
    public GameObject impactFxPrefab;
    public Vector2 impactFxOffset;
    public Vector2 impactFxRandomOffsetRange;
    [Min(0f)] public float impactFxAngleJitter;
    public AudioClip hitAudioClip;
}

public enum CombatActionType
{
    Attack,
    Skill,
    Block,
    Other
}

public enum CombatAttackKind
{
    Light,
    Heavy
}

public enum CombatActionCondition
{
    Any,
    GroundOnly,
    AirOnly
}

public enum CombatInputDirection
{
    Any,
    Up,
    Down,
    Neutral
}

public enum CombatMoveMode
{
    None,
    Driven,
    InputDriven
}

public enum CombatPhaseSustainMode
{
    None,
    Hold,
    Timed,
    Charge
}

public enum CombatMoveApplyMode
{
    Continuous,
    OneShot
}

public enum CombatImpulseXMode
{
    Override,
    OverrideOpposite,
    AddMagnitudeOpposite
}
