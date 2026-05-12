using System;
using UnityEngine;

public enum ActionCommandType
{
    None = 0,
    Attack = 1,
    Skill1 = 2,
    Skill2 = 3
}

public enum CombatSkillSlot
{
    None = -1,
    Slot1 = 0,
    Slot2 = 1
}

public enum ActionTransitionConditionMode
{
    All = 0,
    Any = 1
}

public enum ActionTransitionConditionType
{
    Always = 0,
    InputCommandPressed = 1,
    InputDirection = 2,
    HoldDurationAtLeast = 3,
    ChainWindowOpen = 4,
    CancelWindowOpen = 5,
    BlockWindowOpen = 6,
    ParryWindowOpen = 7,
    CounterWindowOpen = 8,
    LastActionHit = 9,
    LastActionMiss = 10,
    Grounded = 11,
    Airborne = 12,
    HasTag = 13,
    MissingTag = 14,
    ResourceAtLeast = 15
}

[Serializable]
public struct ActionTransitionCondition
{
    public ActionTransitionConditionType type;
    public ActionCommandType command;
    public CombatInputDirection direction;
    public ResourceId resourceId;
    [Min(0f)] public float threshold;
    public string tag;
}

public readonly struct ActionGraphQueryContext
{
    public readonly CombatContext Combat;
    public readonly bool InCombatState;
    public readonly bool AllowStarterTransitions;
    public readonly bool SourceActionEnded;
    public readonly float SourceActionEndElapsed;
    public readonly bool LastActionHit;
    public readonly CombatInputDirection InputDirection;
    public readonly bool AttackPressed;
    public readonly bool Skill1Pressed;
    public readonly bool Skill2Pressed;
    public readonly float AttackHoldDuration;
    public readonly float Skill1HoldDuration;
    public readonly float Skill2HoldDuration;

    public ActionGraphQueryContext(
        CombatContext combat,
        bool inCombatState,
        bool allowStarterTransitions,
        bool sourceActionEnded,
        float sourceActionEndElapsed,
        bool lastActionHit,
        CombatInputDirection inputDirection,
        bool attackPressed,
        bool skill1Pressed,
        bool skill2Pressed,
        float attackHoldDuration,
        float skill1HoldDuration,
        float skill2HoldDuration)
    {
        Combat = combat;
        InCombatState = inCombatState;
        AllowStarterTransitions = allowStarterTransitions;
        SourceActionEnded = sourceActionEnded;
        SourceActionEndElapsed = Mathf.Max(0f, sourceActionEndElapsed);
        LastActionHit = lastActionHit;
        InputDirection = inputDirection;
        AttackPressed = attackPressed;
        Skill1Pressed = skill1Pressed;
        Skill2Pressed = skill2Pressed;
        AttackHoldDuration = Mathf.Max(0f, attackHoldDuration);
        Skill1HoldDuration = Mathf.Max(0f, skill1HoldDuration);
        Skill2HoldDuration = Mathf.Max(0f, skill2HoldDuration);
    }

    public bool IsCommandPressed(ActionCommandType command)
    {
        return command switch
        {
            ActionCommandType.Attack => AttackPressed,
            ActionCommandType.Skill1 => Skill1Pressed,
            ActionCommandType.Skill2 => Skill2Pressed,
            _ => false
        };
    }

    public float GetHoldDuration(ActionCommandType command)
    {
        return command switch
        {
            ActionCommandType.Attack => AttackHoldDuration,
            ActionCommandType.Skill1 => Skill1HoldDuration,
            ActionCommandType.Skill2 => Skill2HoldDuration,
            _ => 0f
        };
    }
}
